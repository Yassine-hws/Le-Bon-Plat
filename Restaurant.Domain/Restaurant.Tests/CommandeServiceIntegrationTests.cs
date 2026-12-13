using Microsoft.EntityFrameworkCore;
using Restaurant.Application.Interfaces;
using Restaurant.Domain.Entities;
using Restaurant.Domain.Enums;
using Restaurant.Infrastructure.Data;
using Restaurant.Infrastructure.Services;

namespace Restaurant.Tests;

public class CommandeServiceIntegrationTests
{
    private static DbContextOptions<RestaurantDbContext> CreateOptions()
    {
        var dbName = "RestaurantDb_Test_" + Guid.NewGuid().ToString("N");
        return new DbContextOptionsBuilder<RestaurantDbContext>()
            .UseSqlServer($"Server=.\\SQLEXPRESS;Database={dbName};Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True")
            .Options;
    }

    private static async Task<(int platA, int platB, int reservationId)> SeedBaseAsync(DbContextOptions<RestaurantDbContext> options)
    {
        using var db = new RestaurantDbContext(options);
        var cat = new Categorie { Nom = "Cat" };
        db.Categories.Add(cat);
        await db.SaveChangesAsync();
        var p1 = new Plat { Nom = "Plat A", CategorieId = cat.Id, Prix = 50m, EstDisponible = true };
        var p2 = new Plat { Nom = "Plat B", CategorieId = cat.Id, Prix = 30m, EstDisponible = true };
        db.Plats.AddRange(p1, p2);
        var client = new Client { Nom = "Dupont", Prenom = "Jean", Email = "j@d.local", Telephone = "0600000000" };
        var table = new TableRestaurant { Numero = "T1", Capacite = 4, EstActive = true };
        db.Clients.Add(client); db.TablesRestaurant.Add(table);
        await db.SaveChangesAsync();
        var resa = new Reservation { ClientId = client.Id, TableRestaurantId = table.Id, DateReservation = DateTime.Today.AddDays(1), HeureDebut = new TimeSpan(12,0,0), HeureFin = new TimeSpan(13,0,0), NombrePersonnes = 2, Statut = StatutReservation.Confirmee };
        db.Reservations.Add(resa);
        await db.SaveChangesAsync();
        return (p1.Id, p2.Id, resa.Id);
    }

    [Fact]
    public async Task CreateCommande_WithMultiplePlats_CalculatesTotals_AndPersists()
    {
        var options = CreateOptions();
        using (var db = new RestaurantDbContext(options)) await db.Database.EnsureCreatedAsync();
        try
        {
            var (p1, p2, resaId) = await SeedBaseAsync(options);
            int commandeId;
            using (var db = new RestaurantDbContext(options))
            {
                var svc = new CommandeService(db);
                var cmd = await svc.CreerCommandeAsync(new Commande { ReservationId = resaId }, new List<CommandeLigneInput>
                {
                    new() { PlatId = p1, Quantite = 2 }, // 100
                    new() { PlatId = p2, Quantite = 3 }  // 90
                });
                commandeId = cmd.Id;
                Assert.Equal(190m, cmd.Total);
                Assert.Equal(2, cmd.Details.Count);
                Assert.Contains(cmd.Details, d => d.PlatId == p1 && d.Quantite == 2 && d.PrixUnitaire == 50m && d.SousTotal == 100m);
                Assert.Contains(cmd.Details, d => d.PlatId == p2 && d.Quantite == 3 && d.PrixUnitaire == 30m && d.SousTotal == 90m);
            }

            using (var db = new RestaurantDbContext(options))
            {
                var saved = await db.Commandes.Include(c => c.Details).FirstAsync(c => c.Id == commandeId);
                Assert.Equal(190m, saved.Total);
                Assert.Equal(2, saved.Details.Count);
                Assert.Equal(StatutCommande.EnCours, saved.Statut);
                Assert.Equal(resaId, saved.ReservationId);
            }
        }
        finally { using var db = new RestaurantDbContext(options); await db.Database.EnsureDeletedAsync(); }
    }

    [Fact]
    public async Task ModifyCommande_UpdatesQuantities_RecalculatesTotal()
    {
        var options = CreateOptions();
        using (var db = new RestaurantDbContext(options)) await db.Database.EnsureCreatedAsync();
        try
        {
            var (p1, p2, resaId) = await SeedBaseAsync(options);
            int commandeId;
            using (var db = new RestaurantDbContext(options))
            {
                var svc = new CommandeService(db);
                var cmd = await svc.CreerCommandeAsync(new Commande { ReservationId = resaId }, new List<CommandeLigneInput>
                {
                    new() { PlatId = p1, Quantite = 1 },
                    new() { PlatId = p2, Quantite = 1 }
                });
                commandeId = cmd.Id;
            }

            using (var db = new RestaurantDbContext(options))
            {
                var svc = new CommandeService(db);
                var updated = await svc.ModifierCommandeAsync(commandeId, resaId, new List<CommandeLigneInput>
                {
                    new() { PlatId = p1, Quantite = 3 }, // 150
                    new() { PlatId = p2, Quantite = 2 }  // 60
                });
                Assert.Equal(210m, updated.Total);
                Assert.Equal(3, updated.Details.First(d => d.PlatId == p1).Quantite);
                Assert.Equal(60m, updated.Details.First(d => d.PlatId == p2).SousTotal);
            }

            using (var db = new RestaurantDbContext(options))
            {
                var saved = await db.Commandes.Include(c => c.Details).FirstAsync(c => c.Id == commandeId);
                Assert.Equal(210m, saved.Total);
            }
        }
        finally { using var db = new RestaurantDbContext(options); await db.Database.EnsureDeletedAsync(); }
    }

    [Fact]
    public async Task Refuse_Quantite_Zero_Or_Negative()
    {
        var options = CreateOptions();
        using (var db = new RestaurantDbContext(options)) await db.Database.EnsureCreatedAsync();
        try
        {
            var (p1, _, resaId) = await SeedBaseAsync(options);
            using (var db = new RestaurantDbContext(options))
            {
                var svc = new CommandeService(db);
                await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CreerCommandeAsync(new Commande { ReservationId = resaId }, new List<CommandeLigneInput>
                {
                    new() { PlatId = p1, Quantite = 0 }
                }));
                await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CreerCommandeAsync(new Commande { ReservationId = resaId }, new List<CommandeLigneInput>
                {
                    new() { PlatId = p1, Quantite = -2 }
                }));
            }
        }
        finally { using var db = new RestaurantDbContext(options); await db.Database.EnsureDeletedAsync(); }
    }

    [Fact]
    public async Task Refuse_Plat_Inexistant_And_Indisponible()
    {
        var options = CreateOptions();
        using (var db = new RestaurantDbContext(options)) await db.Database.EnsureCreatedAsync();
        try
        {
            var (p1, _, resaId) = await SeedBaseAsync(options);
            using (var db = new RestaurantDbContext(options))
            {
                var plat = await db.Plats.FirstAsync(p => p.Id == p1);
                plat.EstDisponible = false;
                await db.SaveChangesAsync();
            }

            using (var db = new RestaurantDbContext(options))
            {
                var svc = new CommandeService(db);
                await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CreerCommandeAsync(new Commande { ReservationId = resaId }, new List<CommandeLigneInput>
                {
                    new() { PlatId = 999999, Quantite = 1 }
                }));
                await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CreerCommandeAsync(new Commande { ReservationId = resaId }, new List<CommandeLigneInput>
                {
                    new() { PlatId = p1, Quantite = 1 }
                }));
            }
        }
        finally { using var db = new RestaurantDbContext(options); await db.Database.EnsureDeletedAsync(); }
    }

    [Fact]
    public async Task PriceSnapshot_IsPreserved_AfterPlatPriceChange()
    {
        var options = CreateOptions();
        using (var db = new RestaurantDbContext(options)) await db.Database.EnsureCreatedAsync();
        try
        {
            var (p1, _, resaId) = await SeedBaseAsync(options);
            int commandeId;
            using (var db = new RestaurantDbContext(options))
            {
                var svc = new CommandeService(db);
                var cmd = await svc.CreerCommandeAsync(new Commande { ReservationId = resaId }, new List<CommandeLigneInput>
                {
                    new() { PlatId = p1, Quantite = 2 }
                });
                commandeId = cmd.Id;
                Assert.Equal(100m, cmd.Total);
            }

            // change catalog price
            using (var db = new RestaurantDbContext(options))
            {
                var plat = await db.Plats.FirstAsync(p => p.Id == p1);
                plat.Prix = 999m;
                await db.SaveChangesAsync();
            }

            // modify commande quantity - should keep historical price 50
            using (var db = new RestaurantDbContext(options))
            {
                var svc = new CommandeService(db);
                var updated = await svc.ModifierCommandeAsync(commandeId, resaId, new List<CommandeLigneInput>
                {
                    new() { PlatId = p1, Quantite = 3 }
                });
                Assert.Equal(150m, updated.Total);
                Assert.Equal(50m, updated.Details.Single().PrixUnitaire);
            }

            using (var db = new RestaurantDbContext(options))
            {
                var detail = await db.DetailsCommande.FirstAsync(d => d.CommandeId == commandeId);
                Assert.Equal(50m, detail.PrixUnitaire);
                Assert.Equal(150m, detail.SousTotal);
            }
        }
        finally { using var db = new RestaurantDbContext(options); await db.Database.EnsureDeletedAsync(); }
    }

    [Fact]
    public async Task Cancel_And_Protections_Work()
    {
        var options = CreateOptions();
        using (var db = new RestaurantDbContext(options)) await db.Database.EnsureCreatedAsync();
        try
        {
            var (p1, _, resaId) = await SeedBaseAsync(options);
            int commandeId;
            using (var db = new RestaurantDbContext(options))
            {
                var svc = new CommandeService(db);
                var cmd = await svc.CreerCommandeAsync(new Commande { ReservationId = resaId }, new List<CommandeLigneInput>
                {
                    new() { PlatId = p1, Quantite = 1 }
                });
                commandeId = cmd.Id;
            }

            // cannot modify after cancel
            using (var db = new RestaurantDbContext(options))
            {
                var svc = new CommandeService(db);
                await svc.ChangerStatutAsync(commandeId, StatutCommande.Annulee);
                await Assert.ThrowsAsync<InvalidOperationException>(() => svc.ModifierCommandeAsync(commandeId, resaId, new List<CommandeLigneInput> { new() { PlatId = p1, Quantite = 2 } }));
                await Assert.ThrowsAsync<InvalidOperationException>(() => svc.ChangerStatutAsync(commandeId, StatutCommande.Terminee));
            }

            // history still exists
            using (var db = new RestaurantDbContext(options))
            {
                var cmd = await db.Commandes.Include(c => c.Details).FirstAsync(c => c.Id == commandeId);
                Assert.Equal(StatutCommande.Annulee, cmd.Statut);
                Assert.Single(cmd.Details);
                Assert.Equal(50m, cmd.Total);
            }
        }
        finally { using var db = new RestaurantDbContext(options); await db.Database.EnsureDeletedAsync(); }
    }

    [Fact]
    public async Task Cancel_Blocked_When_PaidPaymentExists_PendingPaymentsCancelled()
    {
        var options = CreateOptions();
        using (var db = new RestaurantDbContext(options)) await db.Database.EnsureCreatedAsync();
        try
        {
            var (p1, _, resaId) = await SeedBaseAsync(options);
            int cmdWithPaid;
            int cmdWithPending;
            using (var db = new RestaurantDbContext(options))
            {
                var svc = new CommandeService(db);
                cmdWithPaid = (await svc.CreerCommandeAsync(new Commande { ReservationId = resaId }, new List<CommandeLigneInput> { new() { PlatId = p1, Quantite = 1 } })).Id;
                cmdWithPending = (await svc.CreerCommandeAsync(new Commande { ReservationId = resaId }, new List<CommandeLigneInput> { new() { PlatId = p1, Quantite = 1 } })).Id;
            }

            using (var db = new RestaurantDbContext(options))
            {
                db.Paiements.Add(new Paiement { CommandeId = cmdWithPaid, Montant = 50m, MoyenPaiement = MoyenPaiement.Especes, Statut = StatutPaiement.Paye });
                db.Paiements.Add(new Paiement { CommandeId = cmdWithPending, Montant = 50m, MoyenPaiement = MoyenPaiement.Carte, Statut = StatutPaiement.EnAttente });
                await db.SaveChangesAsync();
            }

            using (var db = new RestaurantDbContext(options))
            {
                var svc = new CommandeService(db);
                await Assert.ThrowsAsync<InvalidOperationException>(() => svc.ChangerStatutAsync(cmdWithPaid, StatutCommande.Annulee));

                var cancelled = await svc.ChangerStatutAsync(cmdWithPending, StatutCommande.Annulee);
                Assert.Equal(StatutCommande.Annulee, cancelled.Statut);
            }

            using (var db = new RestaurantDbContext(options))
            {
                var paidCmd = await db.Commandes.FirstAsync(c => c.Id == cmdWithPaid);
                Assert.Equal(StatutCommande.EnCours, paidCmd.Statut); // unchanged
                var pendingPayment = await db.Paiements.FirstAsync(p => p.CommandeId == cmdWithPending);
                Assert.Equal(StatutPaiement.Annule, pendingPayment.Statut);
            }
        }
        finally { using var db = new RestaurantDbContext(options); await db.Database.EnsureDeletedAsync(); }
    }

    [Fact]
    public async Task Create_Refuses_EmptyLines()
    {
        var options = CreateOptions();
        using (var db = new RestaurantDbContext(options)) await db.Database.EnsureCreatedAsync();
        try
        {
            using (var db = new RestaurantDbContext(options))
            {
                var svc = new CommandeService(db);
                await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CreerCommandeAsync(new Commande(), new List<CommandeLigneInput>()));
            }
        }
        finally { using var db = new RestaurantDbContext(options); await db.Database.EnsureDeletedAsync(); }
    }
}
