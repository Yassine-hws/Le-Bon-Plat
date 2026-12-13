using Microsoft.EntityFrameworkCore;
using Restaurant.Application.Interfaces;
using Restaurant.Domain.Entities;
using Restaurant.Domain.Enums;
using Restaurant.Infrastructure.Data;

namespace Restaurant.Infrastructure.Services;

public class PaiementService : IPaiementService
{
    private readonly RestaurantDbContext _db;

    public PaiementService(RestaurantDbContext db)
    {
        _db = db;
    }

    public async Task<Paiement?> GetDetailsAsync(int paiementId, CancellationToken ct = default)
    {
        return await _db.Paiements
            .AsNoTracking()
            .Include(p => p.Commande)
                .ThenInclude(c => c.Reservation)
                    .ThenInclude(r => r!.Client)
            .FirstOrDefaultAsync(p => p.Id == paiementId, ct);
    }

    public async Task<CommandeSolde> GetSoldeCommandeAsync(int commandeId, CancellationToken ct = default)
    {
        var cmd = await _db.Commandes
            .AsNoTracking()
            .Include(c => c.Reservation).ThenInclude(r => r!.Client)
            .FirstOrDefaultAsync(c => c.Id == commandeId, ct)
            ?? throw new InvalidOperationException("Commande introuvable.");

        var totalPaye = await _db.Paiements.AsNoTracking()
            .Where(p => p.CommandeId == commandeId && p.Statut == StatutPaiement.Paye)
            .SumAsync(p => (decimal?)p.Montant, ct) ?? 0m;

        var restant = cmd.Total - totalPaye;
        if (restant < 0) restant = 0;

        return new CommandeSolde
        {
            CommandeId = cmd.Id,
            NumeroCommande = "CMD-" + cmd.Id,
            ClientNom = cmd.Reservation?.Client != null ? $"{cmd.Reservation.Client.Nom} {cmd.Reservation.Client.Prenom}" : "(Sans client)",
            DateCommande = cmd.DateCommande,
            TotalCommande = cmd.Total,
            TotalPaye = totalPaye,
            MontantRestant = restant
        };
    }

    public async Task<Paiement> CreerPaiementAsync(Paiement paiement, CancellationToken ct = default)
    {
        await using var tx = await _db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        try
        {
            var commande = await ChargerCommandeVerrouilleeAsync(paiement.CommandeId, ct);
            ValiderMontant(paiement.Montant);
            ValiderStatutCreation(paiement.Statut);

            var totalPaye = await TotalPayeAsync(paiement.CommandeId, excludePaiementId: null, ct);
            var restant = commande.Total - totalPaye;
            if (paiement.Statut == StatutPaiement.Paye && paiement.Montant > restant)
                throw new InvalidOperationException($"Le montant dépasse le montant restant à payer ({restant:0.00} DH).");
            if (paiement.Montant > commande.Total)
                throw new InvalidOperationException("Le montant du paiement ne peut pas dépasser le total de la commande.");

            // also block creating a Paye payment on cancelled commande
            if (commande.Statut == StatutCommande.Annulee && paiement.Statut == StatutPaiement.Paye)
                throw new InvalidOperationException("Impossible d'enregistrer un paiement payé pour une commande annulée.");

            var entity = new Paiement
            {
                CommandeId = paiement.CommandeId,
                Montant = Math.Round(paiement.Montant, 2, MidpointRounding.AwayFromZero),
                DatePaiement = paiement.DatePaiement == default ? DateTime.Now : paiement.DatePaiement,
                MoyenPaiement = paiement.MoyenPaiement,
                Statut = paiement.Statut
            };

            _db.Paiements.Add(entity);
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

    public async Task<Paiement> ModifierPaiementAsync(Paiement paiement, CancellationToken ct = default)
    {
        await using var tx = await _db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        try
        {
            var entity = await _db.Paiements.FirstOrDefaultAsync(p => p.Id == paiement.Id, ct)
                ?? throw new InvalidOperationException("Paiement introuvable.");

            if (entity.Statut == StatutPaiement.Paye)
                throw new InvalidOperationException("Un paiement déjà payé ne peut pas être modifié.");
            if (entity.Statut == StatutPaiement.Annule)
                throw new InvalidOperationException("Un paiement annulé ne peut pas être modifié.");
            if (entity.Statut == StatutPaiement.Rembourse)
                throw new InvalidOperationException("Un paiement remboursé ne peut pas être modifié.");

            var commande = await ChargerCommandeVerrouilleeAsync(entity.CommandeId, ct);
            ValiderMontant(paiement.Montant);
            ValiderStatutModification(entity.Statut, paiement.Statut);

            var totalPaye = await TotalPayeAsync(entity.CommandeId, excludePaiementId: entity.Id, ct);
            var restant = commande.Total - totalPaye;
            if (paiement.Statut == StatutPaiement.Paye && paiement.Montant > restant)
                throw new InvalidOperationException($"Le montant dépasse le montant restant à payer ({restant:0.00} DH).");
            if (paiement.Montant > commande.Total)
                throw new InvalidOperationException("Le montant du paiement ne peut pas dépasser le total de la commande.");
            if (commande.Statut == StatutCommande.Annulee && paiement.Statut == StatutPaiement.Paye)
                throw new InvalidOperationException("Impossible d'enregistrer un paiement payé pour une commande annulée.");

            entity.Montant = Math.Round(paiement.Montant, 2, MidpointRounding.AwayFromZero);
            entity.DatePaiement = paiement.DatePaiement == default ? entity.DatePaiement : paiement.DatePaiement;
            entity.MoyenPaiement = paiement.MoyenPaiement;
            entity.Statut = paiement.Statut;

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

    public async Task<Paiement> AnnulerPaiementAsync(int paiementId, CancellationToken ct = default)
    {
        await using var tx = await _db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        try
        {
            var entity = await _db.Paiements.FirstOrDefaultAsync(p => p.Id == paiementId, ct)
                ?? throw new InvalidOperationException("Paiement introuvable.");

            if (entity.Statut == StatutPaiement.Annule)
                return entity;
            if (entity.Statut == StatutPaiement.Paye)
                throw new InvalidOperationException("Un paiement déjà payé ne peut pas être annulé. Utilisez un remboursement si nécessaire.");
            if (entity.Statut == StatutPaiement.Rembourse)
                throw new InvalidOperationException("Un paiement remboursé ne peut pas être annulé.");

            entity.Statut = StatutPaiement.Annule;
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

    private async Task<Commande> ChargerCommandeVerrouilleeAsync(int commandeId, CancellationToken ct)
    {
        // Lock the commande row to prevent concurrent overpayments.
        var commande = await _db.Commandes
            .FromSqlInterpolated($"SELECT * FROM Commandes WITH (UPDLOCK, HOLDLOCK) WHERE Id = {commandeId}")
            .FirstOrDefaultAsync(ct);
        if (commande == null)
            throw new InvalidOperationException("La commande sélectionnée est introuvable.");
        return commande;
    }

    private async Task<decimal> TotalPayeAsync(int commandeId, int? excludePaiementId, CancellationToken ct)
    {
        var query = _db.Paiements.AsNoTracking().Where(p => p.CommandeId == commandeId && p.Statut == StatutPaiement.Paye);
        if (excludePaiementId.HasValue)
            query = query.Where(p => p.Id != excludePaiementId.Value);
        return await query.SumAsync(p => (decimal?)p.Montant, ct) ?? 0m;
    }

    private static void ValiderMontant(decimal montant)
    {
        if (montant <= 0)
            throw new InvalidOperationException("Le montant du paiement doit être strictement positif.");
        if (montant > 99999999.99m)
            throw new InvalidOperationException("Le montant du paiement est trop élevé.");
    }

    private static void ValiderStatutCreation(StatutPaiement statut)
    {
        if (statut == StatutPaiement.Rembourse)
            throw new InvalidOperationException("Le statut 'Remboursé' ne peut pas être utilisé lors de la création d'un paiement.");
    }

    private static void ValiderStatutModification(StatutPaiement actuel, StatutPaiement nouveau)
    {
        // Current is EnAttente or Echoue (others blocked earlier). Allow transitions to EnAttente/Echoue/Paye/Annule.
        if (nouveau == StatutPaiement.Rembourse)
            throw new InvalidOperationException("Le statut 'Remboursé' n'est pas autorisé depuis cet écran.");
        if (actuel == StatutPaiement.Echoue && nouveau == StatutPaiement.EnAttente)
            return; // allow retry
    }
}
