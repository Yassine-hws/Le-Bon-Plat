using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.Domain.Entities;
using Restaurant.Domain.Enums;
using Restaurant.Infrastructure.Identity;

namespace Restaurant.Infrastructure.Data;

public static class DbSeeder
{
    public static async Task SeedAsync(IServiceProvider services)
    {
        var context = services.GetRequiredService<RestaurantDbContext>();
        await context.Database.MigrateAsync();

        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();

        string[] roles = ["Admin", "Employe", "Client"];
        foreach (var role in roles)
        {
            if (!await roleManager.RoleExistsAsync(role))
                await roleManager.CreateAsync(new IdentityRole(role));
        }

        await EnsureUserAsync(userManager, "admin@restaurant.local", "Admin", "Systeme", "Admin", "Admin@123!");
        await EnsureUserAsync(userManager, "employe@restaurant.local", "Employe", "Demo", "Employe", "Employe@123!");

        if (!await context.Categories.AnyAsync())
        {
            var categories = new List<Categorie>
            {
                new() { Nom = "Entrées", Description = "Pour bien commencer" },
                new() { Nom = "Plats", Description = "Nos spécialités" },
                new() { Nom = "Desserts", Description = "Douceurs maison" },
                new() { Nom = "Boissons", Description = "Boissons fraîches et chaudes" }
            };
            context.Categories.AddRange(categories);
            await context.SaveChangesAsync();

            context.Plats.AddRange(
                new Plat { CategorieId = categories[0].Id, Nom = "Salade César", Description = "Salade croquante, poulet, parmesan", Prix = 45.00m, EstDisponible = true },
                new Plat { CategorieId = categories[0].Id, Nom = "Soupe du jour", Description = "Préparée chaque matin", Prix = 30.00m, EstDisponible = true },
                new Plat { CategorieId = categories[1].Id, Nom = "Tajine poulet citron", Description = "Tajine traditionnel aux olives", Prix = 85.00m, EstDisponible = true },
                new Plat { CategorieId = categories[1].Id, Nom = "Brochettes mixtes", Description = "Viande et poulet grillés", Prix = 95.00m, EstDisponible = true },
                new Plat { CategorieId = categories[2].Id, Nom = "Tiramisu", Description = "Classique italien", Prix = 35.00m, EstDisponible = true },
                new Plat { CategorieId = categories[3].Id, Nom = "Thé à la menthe", Description = "Thé marocain traditionnel", Prix = 15.00m, EstDisponible = true }
            );
            await context.SaveChangesAsync();
        }

        if (!await context.TablesRestaurant.AnyAsync())
        {
            context.TablesRestaurant.AddRange(
                new TableRestaurant { Numero = "T1", Capacite = 2, Zone = "Salle", EstActive = true },
                new TableRestaurant { Numero = "T2", Capacite = 4, Zone = "Salle", EstActive = true },
                new TableRestaurant { Numero = "T3", Capacite = 4, Zone = "Terrasse", EstActive = true },
                new TableRestaurant { Numero = "T4", Capacite = 6, Zone = "Salle", EstActive = true },
                new TableRestaurant { Numero = "T5", Capacite = 2, Zone = "Terrasse", EstActive = true }
            );
            await context.SaveChangesAsync();
        }

        if (!await context.Clients.AnyAsync())
        {
            context.Clients.Add(new Client { Nom = "Dupont", Prenom = "Marie", Email = "marie.dupont@example.com", Telephone = "0600000001" });
            await context.SaveChangesAsync();
        }
    }

    private static async Task EnsureUserAsync(UserManager<ApplicationUser> userManager, string email, string nom, string prenom, string role, string password)
    {
        var user = await userManager.FindByEmailAsync(email);
        if (user == null)
        {
            user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                Nom = nom,
                Prenom = prenom,
                EstActif = true
            };
            var result = await userManager.CreateAsync(user, password);
            if (!result.Succeeded)
                throw new InvalidOperationException("Erreur seed user: " + string.Join(", ", result.Errors.Select(e => e.Description)));
        }
        if (!await userManager.IsInRoleAsync(user, role))
            await userManager.AddToRoleAsync(user, role);
    }
}
