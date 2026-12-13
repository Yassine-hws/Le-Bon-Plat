using Microsoft.EntityFrameworkCore;
using Restaurant.Domain.Entities;
using Restaurant.Domain.Enums;
using Restaurant.Infrastructure.Data;
using Restaurant.Infrastructure.Services;

namespace Restaurant.Tests;

public class ReservationServiceIntegrationTests
{
    private static DbContextOptions<RestaurantDbContext> CreateOptions()
    {
        var dbName = "RestaurantDb_Test_" + Guid.NewGuid().ToString("N");
        return new DbContextOptionsBuilder<RestaurantDbContext>()
            .UseSqlServer($"Server=.\\SQLEXPRESS;Database={dbName};Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True")
            .Options;
    }

    [Fact]
    public async Task Create_Modify_Overlap_Cancel_Rebook_Works()
    {
        var options = CreateOptions();
        using (var db = new RestaurantDbContext(options))
        {
            await db.Database.EnsureCreatedAsync();
        }

        try
        {
            int clientId;
            int tableId;
            using (var db = new RestaurantDbContext(options))
            {
                var client = new Client { Nom = "Test", Prenom = "Client", Email = "t@t.local", Telephone = "0600000000" };
                var table = new TableRestaurant { Numero = "T1", Capacite = 4, EstActive = true };
                db.Clients.Add(client);
                db.TablesRestaurant.Add(table);
                await db.SaveChangesAsync();
                clientId = client.Id;
                tableId = table.Id;
            }

            var date = DateTime.Today.AddDays(10);
            int resId;
            using (var db = new RestaurantDbContext(options))
            {
                var svc = new ReservationService(db);
                var created = await svc.CreerReservationAsync(new Reservation
                {
                    ClientId = clientId,
                    TableRestaurantId = tableId,
                    DateReservation = date,
                    HeureDebut = new TimeSpan(12, 0, 0),
                    HeureFin = new TimeSpan(14, 0, 0),
                    NombrePersonnes = 2,
                    Statut = StatutReservation.EnAttente
                });
                resId = created.Id;
                Assert.Equal(StatutReservation.EnAttente, created.Statut);
            }

            using (var db = new RestaurantDbContext(options))
            {
                var svc = new ReservationService(db);
                var updated = await svc.ModifierReservationAsync(new Reservation
                {
                    Id = resId,
                    ClientId = clientId,
                    TableRestaurantId = tableId,
                    DateReservation = date,
                    HeureDebut = new TimeSpan(13, 0, 0),
                    HeureFin = new TimeSpan(15, 0, 0),
                    NombrePersonnes = 2,
                    Statut = StatutReservation.EnAttente
                });
                Assert.Equal(new TimeSpan(13, 0, 0), updated.HeureDebut);
            }

            using (var db = new RestaurantDbContext(options))
            {
                var svc = new ReservationService(db);
                var confirmed = await svc.ChangerStatutAsync(resId, StatutReservation.Confirmee);
                Assert.Equal(StatutReservation.Confirmee, confirmed.Statut);
            }

            using (var db = new RestaurantDbContext(options))
            {
                var svc = new ReservationService(db);
                await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CreerReservationAsync(new Reservation
                {
                    ClientId = clientId,
                    TableRestaurantId = tableId,
                    DateReservation = date,
                    HeureDebut = new TimeSpan(14, 0, 0),
                    HeureFin = new TimeSpan(16, 0, 0),
                    NombrePersonnes = 2,
                    Statut = StatutReservation.EnAttente
                }));
            }

            using (var db = new RestaurantDbContext(options))
            {
                var svc = new ReservationService(db);
                var cancelled = await svc.ChangerStatutAsync(resId, StatutReservation.Annulee);
                Assert.Equal(StatutReservation.Annulee, cancelled.Statut);
            }

            using (var db = new RestaurantDbContext(options))
            {
                var svc = new ReservationService(db);
                var rebooked = await svc.CreerReservationAsync(new Reservation
                {
                    ClientId = clientId,
                    TableRestaurantId = tableId,
                    DateReservation = date,
                    HeureDebut = new TimeSpan(13, 0, 0),
                    HeureFin = new TimeSpan(15, 0, 0),
                    NombrePersonnes = 2,
                    Statut = StatutReservation.EnAttente
                });
                Assert.True(rebooked.Id > 0);
            }
        }
        finally
        {
            using var db = new RestaurantDbContext(options);
            await db.Database.EnsureDeletedAsync();
        }
    }
}
