using Microsoft.EntityFrameworkCore;
using Restaurant.Application.Interfaces;
using Restaurant.Domain.Entities;
using Restaurant.Domain.Enums;
using Restaurant.Infrastructure.Data;

namespace Restaurant.Infrastructure.Services;

public class CommandeService : ICommandeService
{
    private readonly RestaurantDbContext _db;

    public CommandeService(RestaurantDbContext db)
    {
        _db = db;
    }

    public async Task<Commande?> GetDetailsAsync(int commandeId, CancellationToken ct = default)
    {
        return await _db.Commandes
            .AsNoTracking()
            .Include(c => c.Reservation).ThenInclude(r => r!.Client)
            .Include(c => c.Reservation).ThenInclude(r => r!.TableRestaurant)
            .Include(c => c.Details).ThenInclude(d => d.Plat)
            .Include(c => c.Paiements)
            .FirstOrDefaultAsync(c => c.Id == commandeId, ct);
    }

    public async Task<Commande> CreerCommandeAsync(Commande commande, IReadOnlyList<CommandeLigneInput> lignes, CancellationToken ct = default)
    {
        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        try
        {
            await ValiderReservationAsync(commande.ReservationId, ct);
            var details = await ConstruireDetailsAsync(lignes, existingDetails: null, ct);
            if (details.Count == 0)
                throw new InvalidOperationException("Une commande doit contenir au moins un plat.");

            var entity = new Commande
            {
                ReservationId = commande.ReservationId,
                DateCommande = DateTime.Now,
                Statut = StatutCommande.EnCours,
                Details = details
            };
            RecalculerTotal(entity);

            _db.Commandes.Add(entity);
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return entity;
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    public async Task<Commande> ModifierCommandeAsync(int commandeId, int? reservationId, IReadOnlyList<CommandeLigneInput> lignes, CancellationToken ct = default)
    {
        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        try
        {
            var entity = await _db.Commandes
                .Include(c => c.Details)
                .FirstOrDefaultAsync(c => c.Id == commandeId, ct)
                ?? throw new InvalidOperationException("Commande introuvable.");

            if (entity.Statut != StatutCommande.EnCours)
                throw new InvalidOperationException("Seules les commandes en cours peuvent être modifiées.");

            await ValiderReservationAsync(reservationId, ct);
            var details = await ConstruireDetailsAsync(lignes, existingDetails: entity.Details.ToList(), ct);
            if (details.Count == 0)
                throw new InvalidOperationException("Une commande doit contenir au moins un plat.");

            entity.ReservationId = reservationId;

            _db.DetailsCommande.RemoveRange(entity.Details);
            entity.Details.Clear();
            foreach (var d in details)
                entity.Details.Add(d);

            RecalculerTotal(entity);
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return entity;
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    public async Task<Commande> ChangerStatutAsync(int commandeId, StatutCommande nouveauStatut, CancellationToken ct = default)
    {
        var entity = await _db.Commandes
            .Include(c => c.Paiements)
            .FirstOrDefaultAsync(c => c.Id == commandeId, ct)
            ?? throw new InvalidOperationException("Commande introuvable.");

        if (entity.Statut == nouveauStatut)
            return entity;

        if (entity.Statut == StatutCommande.Terminee)
            throw new InvalidOperationException("Une commande terminée ne peut plus être modifiée.");
        if (entity.Statut == StatutCommande.Annulee)
            throw new InvalidOperationException("Une commande annulée ne peut plus être modifiée.");

        if (nouveauStatut == StatutCommande.Annulee)
        {
            var hasPaid = entity.Paiements.Any(p => p.Statut == StatutPaiement.Paye);
            if (hasPaid)
                throw new InvalidOperationException("Impossible d'annuler une commande qui possède un paiement validé. Annulez/remboursez d'abord le paiement.");
            foreach (var p in entity.Paiements.Where(p => p.Statut == StatutPaiement.EnAttente))
                p.Statut = StatutPaiement.Annule;
        }

        if (nouveauStatut == StatutCommande.EnCours)
            throw new InvalidOperationException("Transition de statut non autorisée.");

        entity.Statut = nouveauStatut;
        await _db.SaveChangesAsync(ct);
        return entity;
    }

    private async Task ValiderReservationAsync(int? reservationId, CancellationToken ct)
    {
        if (reservationId == null) return;
        var exists = await _db.Reservations.AnyAsync(r => r.Id == reservationId.Value, ct);
        if (!exists)
            throw new InvalidOperationException("La réservation sélectionnée est introuvable.");
    }

    private async Task<List<DetailCommande>> ConstruireDetailsAsync(IReadOnlyList<CommandeLigneInput> lignes, IReadOnlyList<DetailCommande>? existingDetails, CancellationToken ct)
    {
        if (lignes == null) throw new InvalidOperationException("Les lignes de commande sont invalides.");

        // aggregate duplicate plat lines
        var grouped = new Dictionary<int, int>();
        foreach (var l in lignes)
        {
            if (l.PlatId <= 0) throw new InvalidOperationException("Plat invalide dans la commande.");
            if (l.Quantite <= 0) throw new InvalidOperationException("La quantité de chaque plat doit être un entier strictement positif.");
            if (l.Quantite > 999) throw new InvalidOperationException("La quantité d'une ligne est trop élevée (max 999).");
            checked { grouped[l.PlatId] = grouped.TryGetValue(l.PlatId, out var q) ? q + l.Quantite : l.Quantite; }
            if (grouped[l.PlatId] > 999) throw new InvalidOperationException("La quantité totale pour un plat est trop élevée (max 999).");
        }

        if (grouped.Count == 0)
            return new List<DetailCommande>();

        var platIds = grouped.Keys.ToList();
        var plats = await _db.Plats.AsNoTracking().Where(p => platIds.Contains(p.Id)).ToListAsync(ct);
        if (plats.Count != platIds.Count)
            throw new InvalidOperationException("Un ou plusieurs plats sélectionnés sont introuvables.");

        var existingByPlat = (existingDetails ?? Array.Empty<DetailCommande>())
            .GroupBy(d => d.PlatId)
            .ToDictionary(g => g.Key, g => g.First());

        var result = new List<DetailCommande>();
        foreach (var kv in grouped)
        {
            var plat = plats.First(p => p.Id == kv.Key);

            decimal prixUnitaire;
            if (existingByPlat.TryGetValue(kv.Key, out var existing))
            {
                // Preserve historical price captured when the plat was originally added.
                prixUnitaire = existing.PrixUnitaire;
            }
            else
            {
                // New line: enforce availability and snapshot current catalog price.
                if (!plat.EstDisponible)
                    throw new InvalidOperationException($"Le plat '{plat.Nom}' est indisponible et ne peut pas être ajouté à une commande.");
                prixUnitaire = plat.Prix;
            }

            if (prixUnitaire <= 0) throw new InvalidOperationException($"Le prix unitaire du plat '{plat.Nom}' est invalide.");

            var sousTotal = Math.Round(prixUnitaire * kv.Value, 2, MidpointRounding.AwayFromZero);
            result.Add(new DetailCommande
            {
                PlatId = plat.Id,
                Quantite = kv.Value,
                PrixUnitaire = prixUnitaire,
                SousTotal = sousTotal
            });
        }

        return result;
    }

    private static void RecalculerTotal(Commande commande)
    {
        var total = commande.Details.Sum(d => d.SousTotal);
        if (total < 0) throw new InvalidOperationException("Le total de la commande est invalide.");
        commande.Total = Math.Round(total, 2, MidpointRounding.AwayFromZero);
    }
}
