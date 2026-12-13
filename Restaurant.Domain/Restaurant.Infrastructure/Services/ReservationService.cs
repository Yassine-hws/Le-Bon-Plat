using Microsoft.EntityFrameworkCore;
using Restaurant.Application.Interfaces;
using Restaurant.Domain.Entities;
using Restaurant.Domain.Enums;
using Restaurant.Infrastructure.Data;
using System.Data;

namespace Restaurant.Infrastructure.Services;

public class ReservationService : IReservationService
{
    private readonly RestaurantDbContext _db;

    public ReservationService(RestaurantDbContext db)
    {
        _db = db;
    }

    public async Task<bool> EstDisponibleAsync(int tableId, DateTime date, TimeSpan heureDebut, TimeSpan heureFin, int? reservationIdAExclure = null, CancellationToken ct = default)
    {
        var dateOnly = date.Date;
        return !await _db.Reservations.AnyAsync(r =>
            r.TableRestaurantId == tableId &&
            r.DateReservation.Date == dateOnly &&
            r.Statut != StatutReservation.Annulee &&
            r.Statut != StatutReservation.NonHonoree &&
            (reservationIdAExclure == null || r.Id != reservationIdAExclure) &&
            heureDebut < r.HeureFin &&
            heureFin > r.HeureDebut, ct);
    }

    public async Task<IReadOnlyList<TableRestaurant>> GetTablesDisponiblesAsync(DateTime date, TimeSpan heureDebut, TimeSpan heureFin, int nombrePersonnes, int? reservationIdAExclure = null, CancellationToken ct = default)
    {
        if (heureFin <= heureDebut || nombrePersonnes <= 0) return Array.Empty<TableRestaurant>();

        var dateOnly = date.Date;
        var tables = await _db.TablesRestaurant
            .Where(t => t.EstActive && t.Capacite >= nombrePersonnes)
            .OrderBy(t => t.Capacite).ThenBy(t => t.Numero)
            .ToListAsync(ct);

        var occupees = await _db.Reservations
            .Where(r => r.DateReservation.Date == dateOnly
                && r.Statut != StatutReservation.Annulee
                && r.Statut != StatutReservation.NonHonoree
                && (reservationIdAExclure == null || r.Id != reservationIdAExclure)
                && heureDebut < r.HeureFin
                && heureFin > r.HeureDebut)
            .Select(r => r.TableRestaurantId)
            .Distinct()
            .ToListAsync(ct);

        return tables.Where(t => !occupees.Contains(t.Id)).ToList();
    }

    public async Task<Reservation> CreerReservationAsync(Reservation reservation, CancellationToken ct = default)
    {
        ValidateReservation(reservation);

        var strategy = _db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

            await GetAndValidateTableAsync(reservation, ct);
            await EnsureClientExistsAsync(reservation.ClientId, ct);

            var disponible = await EstDisponibleAsync(reservation.TableRestaurantId, reservation.DateReservation, reservation.HeureDebut, reservation.HeureFin, null, ct);
            if (!disponible)
                throw new InvalidOperationException("Cette table est déjà réservée sur ce créneau. Veuillez choisir une autre table ou un autre horaire.");

            reservation.DateReservation = reservation.DateReservation.Date;
            reservation.DateCreation = DateTime.UtcNow;
            if (string.IsNullOrWhiteSpace(reservation.CodeVerification))
                reservation.CodeVerification = Guid.NewGuid().ToString("N");

            _db.Reservations.Add(reservation);
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return reservation;
        });
    }

    public async Task<Reservation> ModifierReservationAsync(Reservation reservation, CancellationToken ct = default)
    {
        if (reservation.Id <= 0) throw new InvalidOperationException("Réservation invalide.");
        ValidateReservation(reservation);

        var strategy = _db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

            var existing = await _db.Reservations.FirstOrDefaultAsync(r => r.Id == reservation.Id, ct)
                ?? throw new InvalidOperationException("Réservation introuvable.");

            await GetAndValidateTableAsync(reservation, ct);
            await EnsureClientExistsAsync(reservation.ClientId, ct);

            var disponible = await EstDisponibleAsync(reservation.TableRestaurantId, reservation.DateReservation, reservation.HeureDebut, reservation.HeureFin, reservation.Id, ct);
            if (!disponible)
                throw new InvalidOperationException("Cette table est déjà réservée sur ce créneau. Veuillez choisir une autre table ou un autre horaire.");

            existing.ClientId = reservation.ClientId;
            existing.TableRestaurantId = reservation.TableRestaurantId;
            existing.DateReservation = reservation.DateReservation.Date;
            existing.HeureDebut = reservation.HeureDebut;
            existing.HeureFin = reservation.HeureFin;
            existing.NombrePersonnes = reservation.NombrePersonnes;
            // Le statut est géré via les actions dédiées (confirmer/refuser/annuler/terminer/non honorée)
            existing.Notes = string.IsNullOrWhiteSpace(reservation.Notes) ? null : reservation.Notes.Trim();

            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return existing;
        });
    }

    public async Task<Reservation> ChangerStatutAsync(int reservationId, StatutReservation nouveauStatut, CancellationToken ct = default)
    {
        var strategy = _db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

            var reservation = await _db.Reservations
                .Include(r => r.TableRestaurant)
                .FirstOrDefaultAsync(r => r.Id == reservationId, ct)
                ?? throw new InvalidOperationException("Réservation introuvable.");

            if (reservation.Statut == nouveauStatut)
                throw new InvalidOperationException($"La réservation est déjà au statut '{LibelleStatut(nouveauStatut)}'.");

            ValidateTransition(reservation.Statut, nouveauStatut);

            // When confirming (or moving to a blocking status), ensure slot is still free (excluding self)
            if (nouveauStatut == StatutReservation.Confirmee)
            {
                var table = await _db.TablesRestaurant.FirstOrDefaultAsync(t => t.Id == reservation.TableRestaurantId, ct)
                    ?? throw new InvalidOperationException("Table introuvable.");
                if (!table.EstActive)
                    throw new InvalidOperationException("Impossible de confirmer : la table n'est plus active.");

                var disponible = await EstDisponibleAsync(reservation.TableRestaurantId, reservation.DateReservation, reservation.HeureDebut, reservation.HeureFin, reservation.Id, ct);
                if (!disponible)
                    throw new InvalidOperationException("Impossible de confirmer : la table est déjà réservée sur ce créneau.");
            }

            reservation.Statut = nouveauStatut;
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return reservation;
        });
    }

    private static void ValidateTransition(StatutReservation actuel, StatutReservation nouveau)
    {
        bool ok = nouveau switch
        {
            StatutReservation.Confirmee => actuel == StatutReservation.EnAttente,
            StatutReservation.Annulee => actuel == StatutReservation.EnAttente || actuel == StatutReservation.Confirmee,
            StatutReservation.Terminee => actuel == StatutReservation.Confirmee,
            StatutReservation.NonHonoree => actuel == StatutReservation.Confirmee || actuel == StatutReservation.EnAttente,
            StatutReservation.EnAttente => false, // no revert to pending via this action
            _ => false
        };

        if (!ok)
            throw new InvalidOperationException($"Transition de statut impossible : '{LibelleStatut(actuel)}' → '{LibelleStatut(nouveau)}'.");
    }

    private static string LibelleStatut(StatutReservation statut) => statut switch
    {
        StatutReservation.EnAttente => "En attente",
        StatutReservation.Confirmee => "Confirmée",
        StatutReservation.Annulee => "Annulée",
        StatutReservation.Terminee => "Terminée",
        StatutReservation.NonHonoree => "Non honorée",
        _ => statut.ToString()
    };

    private static void ValidateReservation(Reservation reservation)
    {
        if (reservation.ClientId <= 0) throw new InvalidOperationException("Veuillez sélectionner un client.");
        if (reservation.TableRestaurantId <= 0) throw new InvalidOperationException("Veuillez sélectionner une table.");
        if (reservation.HeureFin <= reservation.HeureDebut)
            throw new InvalidOperationException("L'heure de fin doit être après l'heure de début.");
        if (reservation.NombrePersonnes <= 0)
            throw new InvalidOperationException("Le nombre de personnes doit être supérieur à zéro.");
    }

    private async Task GetAndValidateTableAsync(Reservation reservation, CancellationToken ct)
    {
        var table = await _db.TablesRestaurant.FirstOrDefaultAsync(t => t.Id == reservation.TableRestaurantId, ct)
            ?? throw new InvalidOperationException("Table introuvable.");
        if (!table.EstActive)
            throw new InvalidOperationException("Cette table n'est pas active.");
        if (reservation.NombrePersonnes > table.Capacite)
            throw new InvalidOperationException($"Le nombre de personnes dépasse la capacité de la table ({table.Capacite}).");
    }

    private async Task EnsureClientExistsAsync(int clientId, CancellationToken ct)
    {
        var exists = await _db.Clients.AnyAsync(c => c.Id == clientId, ct);
        if (!exists) throw new InvalidOperationException("Client introuvable.");
    }
}

