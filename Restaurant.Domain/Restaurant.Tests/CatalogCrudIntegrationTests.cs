using Microsoft.EntityFrameworkCore;
using Restaurant.Domain.Entities;
using Restaurant.Infrastructure.Data;

namespace Restaurant.Tests;

public class CatalogCrudIntegrationTests
{
    private static DbContextOptions<RestaurantDbContext> CreateOptions()
    {
        var dbName = "RestaurantDb_Test_" + Guid.NewGuid().ToString("N");
        return new DbContextOptionsBuilder<RestaurantDbContext>()
            .UseSqlServer($"Server=.\\SQLEXPRESS;Database={dbName};Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True")
            .Options;
    }

    [Fact]
    public async Task Category_Delete_Blocked_When_Plats_Exist_And_Plat_Delete_Blocked_When_Commande_Exists()
    {
        var options = CreateOptions();
        using (var db = new RestaurantDbContext(options))
            await db.Database.EnsureCreatedAsync();

        try
        {
            int categorieId;
            int platId;
            using (var db = new RestaurantDbContext(options))
            {
                var cat = new Categorie { Nom = "Pizzas", Description = "Test" };
                db.Categories.Add(cat);
                await db.SaveChangesAsync();
                categorieId = cat.Id;

                var plat = new Plat { Nom = "Margherita", CategorieId = categorieId, Prix = 80m, EstDisponible = true, ImageUrl = "/images/plats/test.webp" };
                db.Plats.Add(plat);
                await db.SaveChangesAsync();
                platId = plat.Id;
            }

            // Category with plats must not be deletable at DB level (Restrict). App also checks before delete.
            using (var db = new RestaurantDbContext(options))
            {
                var cat = await db.Categories.FirstAsync(c => c.Id == categorieId);
                db.Categories.Remove(cat);
                await Assert.ThrowsAsync<DbUpdateException>(async () => await db.SaveChangesAsync());
            }

            // Add commande history to plat
            using (var db = new RestaurantDbContext(options))
            {
                var table = new TableRestaurant { Numero = "T99", Capacite = 2, EstActive = true };
                var client = new Client { Nom = "Cmd", Prenom = "Test", Email = "cmd@test.local", Telephone = "0600000001" };
                db.TablesRestaurant.Add(table);
                db.Clients.Add(client);
                await db.SaveChangesAsync();
                var resa = new Reservation { ClientId = client.Id, TableRestaurantId = table.Id, DateReservation = DateTime.Today.AddDays(1), HeureDebut = new TimeSpan(12,0,0), HeureFin = new TimeSpan(13,0,0), NombrePersonnes = 2, Statut = Restaurant.Domain.Enums.StatutReservation.Confirmee };
                db.Reservations.Add(resa);
                await db.SaveChangesAsync();
                var cmd = new Commande { ReservationId = resa.Id, Statut = Restaurant.Domain.Enums.StatutCommande.EnCours, DateCommande = DateTime.UtcNow };
                db.Commandes.Add(cmd);
                await db.SaveChangesAsync();
                db.DetailsCommande.Add(new DetailCommande { CommandeId = cmd.Id, PlatId = platId, Quantite = 2, PrixUnitaire = 80m });
                await db.SaveChangesAsync();
            }

            // Plat with history must not be deletable (Restrict)
            using (var db = new RestaurantDbContext(options))
            {
                var plat = await db.Plats.FirstAsync(p => p.Id == platId);
                db.Plats.Remove(plat);
                await Assert.ThrowsAsync<DbUpdateException>(async () => await db.SaveChangesAsync());
            }

            // Plat without history can be deleted
            using (var db = new RestaurantDbContext(options))
            {
                var plat2 = new Plat { Nom = "SansHistorique", CategorieId = categorieId, Prix = 50m, EstDisponible = true };
                db.Plats.Add(plat2);
                await db.SaveChangesAsync();
                db.Plats.Remove(plat2);
                await db.SaveChangesAsync();
                Assert.False(await db.Plats.AnyAsync(p => p.Id == plat2.Id));
            }
        }
        finally
        {
            using var db = new RestaurantDbContext(options);
            await db.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task Plat_ImageUrl_RelativePath_Persists()
    {
        var options = CreateOptions();
        using (var db = new RestaurantDbContext(options))
            await db.Database.EnsureCreatedAsync();
        try
        {
            using (var db = new RestaurantDbContext(options))
            {
                var cat = new Categorie { Nom = "Desserts" };
                db.Categories.Add(cat);
                await db.SaveChangesAsync();
                db.Plats.Add(new Plat { Nom = "Tiramisu", CategorieId = cat.Id, Prix = 45m, ImageUrl = "/images/plats/plat_test.webp", EstDisponible = true });
                await db.SaveChangesAsync();
            }
            using (var db = new RestaurantDbContext(options))
            {
                var plat = await db.Plats.FirstAsync(p => p.Nom == "Tiramisu");
                Assert.Equal("/images/plats/plat_test.webp", plat.ImageUrl);
                Assert.StartsWith("/images/plats/", plat.ImageUrl);
                Assert.DoesNotContain(":\\", plat.ImageUrl);
            }
        }
        finally
        {
            using var db = new RestaurantDbContext(options);
            await db.Database.EnsureDeletedAsync();
        }
    }
}
