using Microsoft.EntityFrameworkCore;
using Restaurant.Application.Interfaces;
using Restaurant.Domain.Entities;
using Restaurant.Infrastructure.Data;
using Restaurant.Infrastructure.Services;

namespace Restaurant.Tests;

public class CsvServiceIntegrationTests
{
    private static DbContextOptions<RestaurantDbContext> CreateOptions()
    {
        var dbName = "RestaurantDb_Test_" + Guid.NewGuid().ToString("N");
        return new DbContextOptionsBuilder<RestaurantDbContext>()
            .UseSqlServer($"Server=.\\SQLEXPRESS;Database={dbName};Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True")
            .Options;
    }

    private async Task SeedAsync(DbContextOptions<RestaurantDbContext> options)
    {
        using var db = new RestaurantDbContext(options);
        await db.Database.EnsureCreatedAsync();
        db.Clients.Add(new Client { Nom = "Existant", Prenom = "Client", Email = "existant@test.local", Telephone = "0600000000", EstActif = true });
        db.TablesRestaurant.Add(new TableRestaurant { Numero = "T1", Capacite = 4, EstActive = true });
        db.TablesRestaurant.Add(new TableRestaurant { Numero = "T2", Capacite = 2, EstActive = true });
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task ImportClients_ValidRowsImported_InvalidAndDuplicatesRejected()
    {
        var options = CreateOptions();
        await SeedAsync(options);

        var csv =
            "Nom;Prenom;Telephone;Email;EstActif\n" +
            "Dupont;Jean;0612345678;jean@test.local;Oui\n" +
            "\"Du;pont\";Marie;0698765432;marie@test.local;Oui\n" + // champ entre guillemets avec ';'
            "Mauvais;Email;0612345678;pas-un-email;Oui\n" +
            "Dupont;Jean;0612345678;JEAN@test.local;Oui\n" + // doublon fichier (casse)
            "Existant;Client;0600000000;existant@test.local;Oui\n"; // doublon base

        CsvImportResult result;
        using (var db = new RestaurantDbContext(options))
        {
            var svc = new CsvService(db, new ReservationService(db));
            result = await svc.ImporterClientsAsync(csv);
        }

        Assert.Equal(2, result.Importes);
        Assert.Equal(3, result.Erreurs.Count);

        using (var db = new RestaurantDbContext(options))
        {
            Assert.True(await db.Clients.AnyAsync(c => c.Email == "jean@test.local"));
            var marie = await db.Clients.FirstOrDefaultAsync(c => c.Email == "marie@test.local");
            Assert.NotNull(marie);
            Assert.Equal("Du;pont", marie!.Nom);
            // Aucune donnée invalide en base
            Assert.False(await db.Clients.AnyAsync(c => c.Email == "pas-un-email"));
        }
    }

    [Fact]
    public async Task ImportClients_BadHeader_Throws()
    {
        var options = CreateOptions();
        await SeedAsync(options);

        using var db = new RestaurantDbContext(options);
        var svc = new CsvService(db, new ReservationService(db));
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => svc.ImporterClientsAsync("Nom;Prenom\nA;B\n"));
    }

    [Fact]
    public async Task ExportClients_ContainsHeaderAndSeededClient()
    {
        var options = CreateOptions();
        await SeedAsync(options);

        string csv;
        using (var db = new RestaurantDbContext(options))
        {
            var svc = new CsvService(db, new ReservationService(db));
            csv = await svc.ExporterClientsAsync();
        }

        Assert.StartsWith("Nom;Prenom;Telephone;Email;EstActif;DateCreation", csv);
        Assert.Contains("existant@test.local", csv);
    }

    [Fact]
    public async Task ImportReservations_RulesApplied_OverlapCapacityAndUnknownRejected()
    {
        var options = CreateOptions();
        await SeedAsync(options);
        var date = DateTime.Today.AddDays(7).ToString("yyyy-MM-dd");

        var csv =
            "EmailClient;NumeroTable;DateReservation;HeureDebut;HeureFin;NombrePersonnes;Statut;Notes\n" +
            $"existant@test.local;T1;{date};12:00;14:00;2;EnAttente;Première\n" +              // OK
            $"existant@test.local;T1;{date};13:00;15:00;2;EnAttente;Chevauchement\n" +          // rejetée (overlap)
            $"existant@test.local;T2;{date};12:00;14:00;9;EnAttente;Trop de monde\n" +           // rejetée (capacité T2=2)
            $"inconnu@test.local;T1;{date};18:00;20:00;2;EnAttente;Client inconnu\n" +           // rejetée (client)
            $"existant@test.local;T9;{date};18:00;20:00;2;EnAttente;Table inconnue\n" +          // rejetée (table)
            $"existant@test.local;T1;{date};18:00;20:00;2;Confirmée;Confirmée importée\n";        // OK statut FR

        CsvImportResult result;
        using (var db = new RestaurantDbContext(options))
        {
            var svc = new CsvService(db, new ReservationService(db));
            result = await svc.ImporterReservationsAsync(csv);
        }

        Assert.Equal(2, result.Importes);
        Assert.Equal(4, result.Erreurs.Count);

        using var verify = new RestaurantDbContext(options);
        var reservations = await verify.Reservations.Include(r => r.TableRestaurant).ToListAsync();
        Assert.Equal(2, reservations.Count);
        Assert.Contains(reservations, r => r.Statut == Restaurant.Domain.Enums.StatutReservation.Confirmee);
        Assert.Contains(reservations, r => r.Notes == "Première");
    }

    [Fact]
    public async Task ExportReservations_RoundTripHeader_AndImportableFormat()
    {
        var options = CreateOptions();
        await SeedAsync(options);
        var date = DateTime.Today.AddDays(3);

        using (var db = new RestaurantDbContext(options))
        {
            var client = await db.Clients.FirstAsync(c => c.Email == "existant@test.local");
            var table = await db.TablesRestaurant.FirstAsync(t => t.Numero == "T1");
            db.Reservations.Add(new Reservation
            {
                ClientId = client.Id,
                TableRestaurantId = table.Id,
                DateReservation = date,
                HeureDebut = new TimeSpan(19, 0, 0),
                HeureFin = new TimeSpan(21, 0, 0),
                NombrePersonnes = 2,
                Statut = Restaurant.Domain.Enums.StatutReservation.EnAttente,
                CodeVerification = Guid.NewGuid().ToString("N"),
                Notes = "Note;avec point-virgule"
            });
            await db.SaveChangesAsync();
        }

        string exporte;
        using (var db = new RestaurantDbContext(options))
        {
            var svc = new CsvService(db, new ReservationService(db));
            exporte = await svc.ExporterReservationsAsync();
        }

        Assert.StartsWith("Id;EmailClient;NomClient;PrenomClient;NumeroTable;DateReservation;HeureDebut;HeureFin;NombrePersonnes;Statut;Notes", exporte);
        Assert.Contains("\"Note;avec point-virgule\"", exporte); // champ échappé
        Assert.Contains("EnAttente", exporte);
    }
}
