using Microsoft.EntityFrameworkCore;
using Restaurant.Application.Interfaces;
using Restaurant.Domain.Entities;
using Restaurant.Domain.Enums;
using Restaurant.Infrastructure.Data;
using Restaurant.Infrastructure.Services;

namespace Restaurant.Tests;

public class PaiementServiceIntegrationTests
{
    private static DbContextOptions<RestaurantDbContext> CreateOptions()
    {
        var dbName = "RestaurantDb_Test_" + Guid.NewGuid().ToString("N");
        return new DbContextOptionsBuilder<RestaurantDbContext>()
            .UseSqlServer($"Server=.\\SQLEXPRESS;Database={dbName};Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True")
            .Options;
    }

    private static async Task<(int commandeId, decimal total)> SeedCommandeAsync(DbContextOptions<RestaurantDbContext> options, decimal total = 500m)
    {
        using var db = new RestaurantDbContext(options);
        var cat = new Categorie { Nom = "Cat" };
        db.Categories.Add(cat); await db.SaveChangesAsync();
        var plat = new Plat { Nom = "Plat", CategorieId = cat.Id, Prix = total, EstDisponible = true };
        var client = new Client { Nom = "Pay", Prenom = "Client", Email = $"p{Guid.NewGuid():N}@local.test", Telephone = "0600000000" };
        var table = new TableRestaurant { Numero = "T" + Guid.NewGuid().ToString("N")[..4], Capacite = 4, EstActive = true };
        db.Plats.Add(plat); db.Clients.Add(client); db.TablesRestaurant.Add(table); await db.SaveChangesAsync();
        var resa = new Reservation { ClientId = client.Id, TableRestaurantId = table.Id, DateReservation = DateTime.Today.AddDays(1), HeureDebut = new TimeSpan(12,0,0), HeureFin = new TimeSpan(13,0,0), NombrePersonnes = 2, Statut = StatutReservation.Confirmee };
        db.Reservations.Add(resa); await db.SaveChangesAsync();
        var cmd = new Commande { ReservationId = resa.Id, DateCommande = DateTime.Now, Statut = StatutCommande.EnCours, Total = total };
        db.Commandes.Add(cmd); await db.SaveChangesAsync();
        db.DetailsCommande.Add(new DetailCommande { CommandeId = cmd.Id, PlatId = plat.Id, Quantite = 1, PrixUnitaire = total, SousTotal = total });
        await db.SaveChangesAsync();
        return (cmd.Id, total);
    }

    [Fact]
    public async Task CreatePaiement_Valid_Persists_AndSolde()
    {
        var options = CreateOptions();
        using (var db = new RestaurantDbContext(options)) await db.Database.EnsureCreatedAsync();
        try
        {
            var (cmdId, _) = await SeedCommandeAsync(options, 200m);
            using (var db = new RestaurantDbContext(options))
            {
                var svc = new PaiementService(db);
                var p = await svc.CreerPaiementAsync(new Paiement { CommandeId = cmdId, Montant = 200m, DatePaiement = DateTime.Today, MoyenPaiement = MoyenPaiement.Carte, Statut = StatutPaiement.Paye });
                Assert.True(p.Id > 0);
                var solde = await svc.GetSoldeCommandeAsync(cmdId);
                Assert.Equal(200m, solde.TotalPaye);
                Assert.Equal(0m, solde.MontantRestant);
                Assert.True(solde.EstSoldee);
            }
        }
        finally { using var db = new RestaurantDbContext(options); await db.Database.EnsureDeletedAsync(); }
    }

    [Fact]
    public async Task Refuse_Montant_Nul_Ou_Negatif_Et_Commande_Inexistante()
    {
        var options = CreateOptions();
        using (var db = new RestaurantDbContext(options)) await db.Database.EnsureCreatedAsync();
        try
        {
            var (cmdId, _) = await SeedCommandeAsync(options, 100m);
            using (var db = new RestaurantDbContext(options))
            {
                var svc = new PaiementService(db);
                await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CreerPaiementAsync(new Paiement { CommandeId = cmdId, Montant = 0m, MoyenPaiement = MoyenPaiement.Especes, Statut = StatutPaiement.Paye }));
                await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CreerPaiementAsync(new Paiement { CommandeId = cmdId, Montant = -5m, MoyenPaiement = MoyenPaiement.Especes, Statut = StatutPaiement.Paye }));
                await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CreerPaiementAsync(new Paiement { CommandeId = 999999, Montant = 10m, MoyenPaiement = MoyenPaiement.Especes, Statut = StatutPaiement.Paye }));
            }
        }
        finally { using var db = new RestaurantDbContext(options); await db.Database.EnsureDeletedAsync(); }
    }

    [Fact]
    public async Task Paiements_Partiels_Multiples_Et_Restant()
    {
        var options = CreateOptions();
        using (var db = new RestaurantDbContext(options)) await db.Database.EnsureCreatedAsync();
        try
        {
            var (cmdId, _) = await SeedCommandeAsync(options, 500m);
            using (var db = new RestaurantDbContext(options))
            {
                var svc = new PaiementService(db);
                await svc.CreerPaiementAsync(new Paiement { CommandeId = cmdId, Montant = 200m, DatePaiement = DateTime.Today, MoyenPaiement = MoyenPaiement.Especes, Statut = StatutPaiement.Paye });
                var s1 = await svc.GetSoldeCommandeAsync(cmdId);
                Assert.Equal(200m, s1.TotalPaye); Assert.Equal(300m, s1.MontantRestant);

                await svc.CreerPaiementAsync(new Paiement { CommandeId = cmdId, Montant = 300m, DatePaiement = DateTime.Today, MoyenPaiement = MoyenPaiement.Carte, Statut = StatutPaiement.Paye });
                var s2 = await svc.GetSoldeCommandeAsync(cmdId);
                Assert.Equal(500m, s2.TotalPaye); Assert.Equal(0m, s2.MontantRestant); Assert.True(s2.EstSoldee);
            }
        }
        finally { using var db = new RestaurantDbContext(options); await db.Database.EnsureDeletedAsync(); }
    }

    [Fact]
    public async Task Refuse_Depassement_Montant_Total()
    {
        var options = CreateOptions();
        using (var db = new RestaurantDbContext(options)) await db.Database.EnsureCreatedAsync();
        try
        {
            var (cmdId, _) = await SeedCommandeAsync(options, 500m);
            using (var db = new RestaurantDbContext(options))
            {
                var svc = new PaiementService(db);
                await svc.CreerPaiementAsync(new Paiement { CommandeId = cmdId, Montant = 200m, MoyenPaiement = MoyenPaiement.Especes, Statut = StatutPaiement.Paye });
                await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CreerPaiementAsync(new Paiement { CommandeId = cmdId, Montant = 400m, MoyenPaiement = MoyenPaiement.Carte, Statut = StatutPaiement.Paye }));
            }
        }
        finally { using var db = new RestaurantDbContext(options); await db.Database.EnsureDeletedAsync(); }
    }

    [Fact]
    public async Task Annule_Et_EnAttente_Ne_Sont_Pas_Comptabilises()
    {
        var options = CreateOptions();
        using (var db = new RestaurantDbContext(options)) await db.Database.EnsureCreatedAsync();
        try
        {
            var (cmdId, _) = await SeedCommandeAsync(options, 500m);
            int payeId;
            using (var db = new RestaurantDbContext(options))
            {
                var svc = new PaiementService(db);
                var paye = await svc.CreerPaiementAsync(new Paiement { CommandeId = cmdId, Montant = 100m, MoyenPaiement = MoyenPaiement.Especes, Statut = StatutPaiement.Paye });
                payeId = paye.Id;
                await svc.CreerPaiementAsync(new Paiement { CommandeId = cmdId, Montant = 150m, MoyenPaiement = MoyenPaiement.Carte, Statut = StatutPaiement.EnAttente });
                var s = await svc.GetSoldeCommandeAsync(cmdId);
                Assert.Equal(100m, s.TotalPaye); // pending not counted
                Assert.Equal(400m, s.MontantRestant);
            }

            // cancel the paid? not allowed by rule; cancel pending instead
            int pendingId;
            using (var db = new RestaurantDbContext(options))
            {
                var pending = await db.Paiements.FirstAsync(p => p.CommandeId == cmdId && p.Statut == StatutPaiement.EnAttente);
                pendingId = pending.Id;
            }
            using (var db = new RestaurantDbContext(options))
            {
                var svc = new PaiementService(db);
                await svc.AnnulerPaiementAsync(pendingId);
                var s = await svc.GetSoldeCommandeAsync(cmdId);
                Assert.Equal(100m, s.TotalPaye);
                Assert.Equal(400m, s.MontantRestant);
            }

            using (var db = new RestaurantDbContext(options))
            {
                var pending = await db.Paiements.FirstAsync(p => p.Id == pendingId);
                Assert.Equal(StatutPaiement.Annule, pending.Statut);
                Assert.True(await db.Paiements.AnyAsync(p => p.Id == payeId));
            }
        }
        finally { using var db = new RestaurantDbContext(options); await db.Database.EnsureDeletedAsync(); }
    }

    [Fact]
    public async Task Annulation_Conserve_Historique_Et_Refuse_Si_Deja_Paye()
    {
        var options = CreateOptions();
        using (var db = new RestaurantDbContext(options)) await db.Database.EnsureCreatedAsync();
        try
        {
            var (cmdId, _) = await SeedCommandeAsync(options, 100m);
            int payeId;
            using (var db = new RestaurantDbContext(options))
            {
                var svc = new PaiementService(db);
                var p = await svc.CreerPaiementAsync(new Paiement { CommandeId = cmdId, Montant = 50m, MoyenPaiement = MoyenPaiement.Especes, Statut = StatutPaiement.Paye });
                payeId = p.Id;
                await Assert.ThrowsAsync<InvalidOperationException>(() => svc.AnnulerPaiementAsync(payeId)); // paid cannot be cancelled
                await Assert.ThrowsAsync<InvalidOperationException>(() => svc.ModifierPaiementAsync(new Paiement { Id = payeId, CommandeId = cmdId, Montant = 40m, DatePaiement = DateTime.Today, MoyenPaiement = MoyenPaiement.Especes, Statut = StatutPaiement.Paye }));
            }
            using (var db = new RestaurantDbContext(options))
            {
                Assert.True(await db.Paiements.AnyAsync(p => p.Id == payeId));
                var p = await db.Paiements.FirstAsync(x => x.Id == payeId);
                Assert.Equal(50m, p.Montant);
                Assert.Equal(StatutPaiement.Paye, p.Statut);
            }
        }
        finally { using var db = new RestaurantDbContext(options); await db.Database.EnsureDeletedAsync(); }
    }

    [Fact]
    public async Task Protection_Concurrence_Depassement()
    {
        var options = CreateOptions();
        using (var db = new RestaurantDbContext(options)) await db.Database.EnsureCreatedAsync();
        try
        {
            var (cmdId, _) = await SeedCommandeAsync(options, 100m);
            // simulate concurrent attempts: run two creations in parallel against same DB
            var t1 = Task.Run(async () =>
            {
                using var db = new RestaurantDbContext(options);
                var svc = new PaiementService(db);
                try { await svc.CreerPaiementAsync(new Paiement { CommandeId = cmdId, Montant = 80m, MoyenPaiement = MoyenPaiement.Especes, Statut = StatutPaiement.Paye }); return true; }
                catch (InvalidOperationException) { return false; }
                catch (DbUpdateException) { return false; }
            });
            var t2 = Task.Run(async () =>
            {
                using var db = new RestaurantDbContext(options);
                var svc = new PaiementService(db);
                try { await svc.CreerPaiementAsync(new Paiement { CommandeId = cmdId, Montant = 80m, MoyenPaiement = MoyenPaiement.Carte, Statut = StatutPaiement.Paye }); return true; }
                catch (InvalidOperationException) { return false; }
                catch (DbUpdateException) { return false; }
            });
            var results = await Task.WhenAll(t1, t2);
            Assert.Single(results, r => r); // only one should succeed

            using (var db = new RestaurantDbContext(options))
            {
                var svc = new PaiementService(db);
                var solde = await svc.GetSoldeCommandeAsync(cmdId);
                Assert.Equal(80m, solde.TotalPaye);
                Assert.Equal(20m, solde.MontantRestant);
                var count = await db.Paiements.CountAsync(p => p.CommandeId == cmdId && p.Statut == StatutPaiement.Paye);
                Assert.Equal(1, count);
            }
        }
        finally { using var db = new RestaurantDbContext(options); await db.Database.EnsureDeletedAsync(); }
    }
}

