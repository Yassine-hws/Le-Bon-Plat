using Microsoft.EntityFrameworkCore;
using Restaurant.Domain.Entities;
using Restaurant.Infrastructure.Data;

namespace Restaurant.Tests;

public class ClientCrudIntegrationTests
{
    private static DbContextOptions<RestaurantDbContext> CreateOptions()
    {
        var dbName = "RestaurantDb_Test_" + Guid.NewGuid().ToString("N");
        return new DbContextOptionsBuilder<RestaurantDbContext>()
            .UseSqlServer($"Server=.\\SQLEXPRESS;Database={dbName};Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True")
            .Options;
    }

    [Fact]
    public async Task Add_Update_Search_Delete_Client_Works_And_DeleteBlocked_WhenReservationsExist()
    {
        var options = CreateOptions();
        using (var db = new RestaurantDbContext(options))
        {
            await db.Database.EnsureCreatedAsync();
        }

        try
        {
            int clientId;
            using (var db = new RestaurantDbContext(options))
            {
                var client = new Client { Nom = "Dupont", Prenom = "Jean", Email = "jean.dupont@test.local", Telephone = "0601020304", EstActif = true };
                db.Clients.Add(client);
                await db.SaveChangesAsync();
                clientId = client.Id;
                Assert.True(clientId > 0);
            }

            using (var db = new RestaurantDbContext(options))
            {
                var client = await db.Clients.FirstAsync(c => c.Id == clientId);
                client.Prenom = "Jean-Pierre";
                client.Telephone = "0699999999";
                client.EstActif = false;
                await db.SaveChangesAsync();
            }

            using (var db = new RestaurantDbContext(options))
            {
                var found = await db.Clients.Where(c => EF.Functions.Like(c.Nom, "%Dup%") && EF.Functions.Like(c.Telephone, "%999%"))
                    .ToListAsync();
                Assert.Single(found);
                Assert.Equal("Jean-Pierre", found[0].Prenom);
                Assert.False(found[0].EstActif);
            }

            // create reservation -> delete must be blocked
            using (var db = new RestaurantDbContext(options))
            {
                var table = new TableRestaurant { Numero = "T1", Capacite = 4, EstActive = true };
                db.TablesRestaurant.Add(table);
                await db.SaveChangesAsync();
                db.Reservations.Add(new Reservation
                {
                    ClientId = clientId,
                    TableRestaurantId = table.Id,
                    DateReservation = DateTime.Today.AddDays(1),
                    HeureDebut = new TimeSpan(12, 0, 0),
                    HeureFin = new TimeSpan(14, 0, 0),
                    NombrePersonnes = 2,
                    Statut = Restaurant.Domain.Enums.StatutReservation.EnAttente,
                    CodeVerification = Guid.NewGuid().ToString("N")
                });
                await db.SaveChangesAsync();
            }

            using (var db = new RestaurantDbContext(options))
            {
                var client = await db.Clients.Include(c => c.Reservations).FirstAsync(c => c.Id == clientId);
                Assert.True(client.Reservations.Any()); // business rule: app blocks deletion
            }

            // DB-level safety: deleting a client with reservations should fail
            using (var db = new RestaurantDbContext(options))
            {
                var client = await db.Clients.FirstAsync(c => c.Id == clientId);
                db.Clients.Remove(client);
                await Assert.ThrowsAnyAsync<Exception>(async () => await db.SaveChangesAsync());
            }

            // client without reservations can be deleted
            using (var db = new RestaurantDbContext(options))
            {
                var c2 = new Client { Nom = "SansResa", Prenom = "Test", Email = "sans@test.local", Telephone = "0611111111" };
                db.Clients.Add(c2);
                await db.SaveChangesAsync();
                db.Clients.Remove(c2);
                await db.SaveChangesAsync();
                Assert.False(await db.Clients.AnyAsync(x => x.Id == c2.Id));
            }
        }
        finally
        {
            using var db = new RestaurantDbContext(options);
            await db.Database.EnsureDeletedAsync();
        }
    }
}
