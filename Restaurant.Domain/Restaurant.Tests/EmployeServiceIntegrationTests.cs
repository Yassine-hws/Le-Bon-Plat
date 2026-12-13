using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.Application.Interfaces;
using Restaurant.Domain.Entities;
using Restaurant.Infrastructure.Data;
using Restaurant.Infrastructure.Identity;
using Restaurant.Infrastructure.Services;

namespace Restaurant.Tests;

public class EmployeServiceIntegrationTests
{
    private sealed class TestHarness : IAsyncDisposable
    {
        public ServiceProvider Provider { get; }
        public string DbName { get; }
        public TestHarness(ServiceProvider provider, string dbName) { Provider = provider; DbName = dbName; }
        public async ValueTask DisposeAsync()
        {
            using var scope = Provider.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<RestaurantDbContext>();
            await db.Database.EnsureDeletedAsync();
            await Provider.DisposeAsync();
        }
    }

    private static async Task<TestHarness> CreateHarnessAsync()
    {
        var dbName = "RestaurantDb_Test_" + Guid.NewGuid().ToString("N");
        var conn = $"Server=.\\SQLEXPRESS;Database={dbName};Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True";
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<RestaurantDbContext>(o => o.UseSqlServer(conn));
        services.AddIdentityCore<ApplicationUser>(options =>
        {
            options.Password.RequireDigit = true;
            options.Password.RequiredLength = 6;
            options.Password.RequireNonAlphanumeric = false;
            options.Password.RequireUppercase = true;
            options.Password.RequireLowercase = true;
            options.User.RequireUniqueEmail = true;
        })
        .AddRoles<IdentityRole>()
        .AddEntityFrameworkStores<RestaurantDbContext>();
        services.AddScoped<IEmployeService, EmployeService>();

        var sp = services.BuildServiceProvider();
        using (var scope = sp.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RestaurantDbContext>();
            await db.Database.MigrateAsync();
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            foreach (var r in new[] { "Admin", "Employe", "Client" })
                if (!await roleManager.RoleExistsAsync(r)) await roleManager.CreateAsync(new IdentityRole(r));
        }
        return new TestHarness(sp, dbName);
    }

    private static async Task<ApplicationUser> CreateAdminAsync(ServiceProvider sp, string email = "admin@test.local")
    {
        using var scope = sp.CreateScope();
        var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = new ApplicationUser { UserName = email, Email = email, Nom = "Admin", Prenom = "Test", EmailConfirmed = true, EstActif = true };
        var res = await um.CreateAsync(admin, "Admin@123!");
        Assert.True(res.Succeeded, string.Join(";", res.Errors.Select(e => e.Description)));
        await um.AddToRoleAsync(admin, "Admin");
        return (await um.FindByEmailAsync(email))!;
    }

    private static async Task<ApplicationUser> CreateEmployeUserAsync(ServiceProvider sp, string email = "emp@test.local")
    {
        using var scope = sp.CreateScope();
        var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser { UserName = email, Email = email, Nom = "Emp", Prenom = "User", EmailConfirmed = true, EstActif = true };
        var res = await um.CreateAsync(user, "Employe@123!");
        Assert.True(res.Succeeded, string.Join(";", res.Errors.Select(e => e.Description)));
        await um.AddToRoleAsync(user, "Employe");
        return (await um.FindByEmailAsync(email))!;
    }

    [Fact]
    public async Task CreateEmploye_WithIdentityAccount_AssignsEmployeRole()
    {
        await using var h = await CreateHarnessAsync();
        var admin = await CreateAdminAsync(h.Provider);
        using var scope = h.Provider.CreateScope();
        var svc = scope.ServiceProvider.GetRequiredService<IEmployeService>();
        var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var emp = await svc.CreerEmployeAsync(new Employe
        {
            Nom = "Diallo", Prenom = "Awa", Email = "awa@resto.local", Telephone = "0611223344",
            Poste = "Serveuse", DateEmbauche = DateTime.Today, EstActif = true
        }, creerCompte: true, motDePasseInitial: "Employe@123!", adminUserId: admin.Id);

        Assert.True(emp.Id > 0);
        Assert.False(string.IsNullOrWhiteSpace(emp.IdentityUserId));
        var user = await um.FindByIdAsync(emp.IdentityUserId!);
        Assert.NotNull(user);
        Assert.True(await um.IsInRoleAsync(user!, "Employe"));
        Assert.False(await um.IsInRoleAsync(user!, "Admin"));
        Assert.Equal("awa@resto.local", user!.Email);
        Assert.True(user.EstActif);
    }

    [Fact]
    public async Task ModifyEmploye_UpdatesInfo_AndKeepsIdentityInSync()
    {
        await using var h = await CreateHarnessAsync();
        var admin = await CreateAdminAsync(h.Provider);
        int empId;
        using (var scope = h.Provider.CreateScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<IEmployeService>();
            var emp = await svc.CreerEmployeAsync(new Employe { Nom = "Old", Prenom = "Name", Email = "old@resto.local", Poste = "Caissier", DateEmbauche = DateTime.Today, EstActif = true }, true, "Employe@123!", admin.Id);
            empId = emp.Id;
        }
        using (var scope = h.Provider.CreateScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<IEmployeService>();
            var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var updated = await svc.ModifierEmployeAsync(new Employe { Id = empId, Nom = "New", Prenom = "Nom", Email = "new@resto.local", Poste = "Chef", DateEmbauche = DateTime.Today.AddDays(-10), Telephone = "0700000000", EstActif = true }, admin.Id);
            Assert.Equal("New", updated.Nom);
            Assert.Equal("new@resto.local", updated.Email);
            var linked = await um.FindByEmailAsync("new@resto.local");
            Assert.NotNull(linked);
            Assert.Equal("New", linked!.Nom);
            Assert.Equal("Nom", linked.Prenom);
        }
    }

    [Fact]
    public async Task Refuse_DuplicateEmail_And_AssociateExistingAccount()
    {
        await using var h = await CreateHarnessAsync();
        var admin = await CreateAdminAsync(h.Provider);

        // create an identity account to associate later
        using (var scope = h.Provider.CreateScope())
        {
            var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var existing = new ApplicationUser { UserName = "exist@resto.local", Email = "exist@resto.local", Nom = "Ex", Prenom = "Ist", EmailConfirmed = true, EstActif = true };
            var r = await um.CreateAsync(existing, "Employe@123!");
            Assert.True(r.Succeeded);
            // no role yet
        }

        int empId;
        using (var scope = h.Provider.CreateScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<IEmployeService>();
            var emp = await svc.CreerEmployeAsync(new Employe { Nom = "Sans", Prenom = "Compte", Email = "exist@resto.local", Poste = "Serveur", DateEmbauche = DateTime.Today, EstActif = true }, creerCompte: false, motDePasseInitial: null, adminUserId: admin.Id);
            empId = emp.Id;
            Assert.Null(emp.IdentityUserId);
        }

        // duplicate email blocked
        using (var scope = h.Provider.CreateScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<IEmployeService>();
            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CreerEmployeAsync(new Employe { Nom = "Dup", Prenom = "Dup", Email = "exist@resto.local", Poste = "P", DateEmbauche = DateTime.Today, EstActif = true }, false, null, admin.Id));
        }

        // associate existing account
        using (var scope = h.Provider.CreateScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<IEmployeService>();
            var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var linked = await svc.AssocierCompteExistantAsync(empId, "exist@resto.local", admin.Id);
            Assert.False(string.IsNullOrWhiteSpace(linked.IdentityUserId));
            var user = await um.FindByEmailAsync("exist@resto.local");
            Assert.NotNull(user);
            Assert.True(await um.IsInRoleAsync(user!, "Employe"));
        }
    }

    [Fact]
    public async Task Refuse_CreateAdminByEmploye_And_ProtectAdminAccount()
    {
        await using var h = await CreateHarnessAsync();
        var admin = await CreateAdminAsync(h.Provider);
        var empUser = await CreateEmployeUserAsync(h.Provider, "empactor@resto.local");

        // employee actor cannot create employee
        using (var scope = h.Provider.CreateScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<IEmployeService>();
            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.CreerEmployeAsync(new Employe { Nom = "X", Prenom = "Y", Email = "x@resto.local", Poste = "P", DateEmbauche = DateTime.Today, EstActif = true }, false, null, empUser.Id));
        }

        // cannot associate admin account to employee
        int empId;
        using (var scope = h.Provider.CreateScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<IEmployeService>();
            var emp = await svc.CreerEmployeAsync(new Employe { Nom = "Target", Prenom = "Emp", Email = "target@resto.local", Poste = "P", DateEmbauche = DateTime.Today, EstActif = true }, false, null, admin.Id);
            empId = emp.Id;
            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.AssocierCompteExistantAsync(empId, "admin@test.local", admin.Id));
        }

        // cannot disable an admin-linked situation / cannot reset admin password via module
        using (var scope = h.Provider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RestaurantDbContext>();
            // simulate an employee record linked to admin identity (should still be protected)
            var adminEmp = new Employe { Nom = "Admin", Prenom = "Linked", Email = "admin@test.local", Poste = "Boss", DateEmbauche = DateTime.Today, EstActif = true, IdentityUserId = admin.Id };
            db.Employes.Add(adminEmp); await db.SaveChangesAsync();
            var svc = scope.ServiceProvider.GetRequiredService<IEmployeService>();
            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.SetActifAsync(adminEmp.Id, false, admin.Id));
            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.ReinitialiserMotDePasseAsync(adminEmp.Id, "NewPass@123!", admin.Id));
        }
    }

    [Fact]
    public async Task DisableEmploye_DisablesIdentity_And_LoginRejected()
    {
        await using var h = await CreateHarnessAsync();
        var admin = await CreateAdminAsync(h.Provider);
        int empId;
        using (var scope = h.Provider.CreateScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<IEmployeService>();
            var emp = await svc.CreerEmployeAsync(new Employe { Nom = "Log", Prenom = "In", Email = "login@resto.local", Poste = "Serveur", DateEmbauche = DateTime.Today, EstActif = true }, true, "Employe@123!", admin.Id);
            empId = emp.Id;
        }

        using (var scope = h.Provider.CreateScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<IEmployeService>();
            await svc.SetActifAsync(empId, false, admin.Id);
        }

        using (var scope = h.Provider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RestaurantDbContext>();
            var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var emp = await db.Employes.FirstAsync(e => e.Id == empId);
            var user = await um.FindByEmailAsync("login@resto.local");
            Assert.NotNull(user);
            Assert.False(emp.EstActif);
            Assert.False(user!.EstActif);

            // same check as WPF login
            var canLogin = user != null && user.EstActif && await um.CheckPasswordAsync(user, "Employe@123!");
            Assert.False(canLogin);
        }
    }

    [Fact]
    public async Task ReactivateEmploye_RestoresLogin_And_Coherence()
    {
        await using var h = await CreateHarnessAsync();
        var admin = await CreateAdminAsync(h.Provider);
        int empId;
        using (var scope = h.Provider.CreateScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<IEmployeService>();
            var emp = await svc.CreerEmployeAsync(new Employe { Nom = "Re", Prenom = "Act", Email = "react@resto.local", Poste = "Serveur", DateEmbauche = DateTime.Today, EstActif = true }, true, "Employe@123!", admin.Id);
            empId = emp.Id;
        }
        using (var scope = h.Provider.CreateScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<IEmployeService>();
            await svc.SetActifAsync(empId, false, admin.Id);
            await svc.SetActifAsync(empId, true, admin.Id);
        }
        using (var scope = h.Provider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RestaurantDbContext>();
            var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var emp = await db.Employes.FirstAsync(e => e.Id == empId);
            var user = await um.FindByEmailAsync("react@resto.local");
            Assert.True(emp.EstActif);
            Assert.True(user!.EstActif);
            var canLogin = user.EstActif && await um.CheckPasswordAsync(user, "Employe@123!");
            Assert.True(canLogin);
        }
    }

    [Fact]
    public async Task CreateOrResetEmployeAccount_ForcesPasswordChangeAtFirstLogin()
    {
        await using var h = await CreateHarnessAsync();
        var admin = await CreateAdminAsync(h.Provider);

        int empId;
        using (var scope = h.Provider.CreateScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<IEmployeService>();
            var emp = await svc.CreerEmployeAsync(new Employe { Nom = "Force", Prenom = "Change", Email = "force@resto.local", Poste = "Serveur", DateEmbauche = DateTime.Today, EstActif = true }, true, "Employe@123!", admin.Id);
            empId = emp.Id;
        }

        // Compte créé par l'admin : changement obligatoire au premier accès web.
        using (var scope = h.Provider.CreateScope())
        {
            var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await um.FindByEmailAsync("force@resto.local");
            Assert.NotNull(user);
            Assert.True(user!.MustChangePassword);

            // Réinitialisation par l'admin : obligation réarmée après levée manuelle.
            user.MustChangePassword = false;
            await um.UpdateAsync(user);
        }
        using (var scope = h.Provider.CreateScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<IEmployeService>();
            await svc.ReinitialiserMotDePasseAsync(empId, "Nouveau@123!", admin.Id);
        }
        using (var scope = h.Provider.CreateScope())
        {
            var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var apresReset = await um.FindByEmailAsync("force@resto.local");
            Assert.True(apresReset!.MustChangePassword);
            Assert.True(await um.CheckPasswordAsync(apresReset, "Nouveau@123!"));
        }
    }
}
