using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.Application.Interfaces;
using Restaurant.Infrastructure.Data;
using Restaurant.Infrastructure.Identity;
using Restaurant.Infrastructure.Services;
using System.IO;
using System.Windows;

namespace Restaurant.BackOffice;

public partial class App : System.Windows.Application
{
    public static IServiceProvider Services { get; private set; } = null!;
    public static IConfiguration Configuration { get; private set; } = null!;
    public static ApplicationUser? CurrentUser { get; set; }
    public static IList<string> CurrentRoles { get; set; } = new List<string>();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var baseDir = AppDomain.CurrentDomain.BaseDirectory;
        Configuration = new ConfigurationBuilder()
            .SetBasePath(baseDir)
            .AddJsonFile("appsettings.json", optional: true)
            .AddJsonFile(Path.Combine(baseDir, "appsettings.json"), optional: true)
            .Build();

        var services = new ServiceCollection();
        var conn = Configuration.GetConnectionString("DefaultConnection")
            ?? "Server=.\\SQLEXPRESS;Database=RestaurantDb;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True";

        services.AddDbContext<RestaurantDbContext>(options => options.UseSqlServer(conn));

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

        services.AddLogging();
        services.AddScoped<IPaiementService, PaiementService>();
        services.AddScoped<ICsvService, CsvService>();
        services.AddScoped<IReservationService, ReservationService>();
        services.AddScoped<ICommandeService, CommandeService>();
        services.AddScoped<IEmployeService, EmployeService>();
        services.AddScoped<IEmailService, SmtpEmailService>();
        services.AddScoped<IQrCodeService, QrCodeService>();
        services.AddScoped<IPdfService, PdfService>();
        services.AddSingleton(Configuration);

        Services = services.BuildServiceProvider();

        try
        {
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<RestaurantDbContext>();
            db.Database.Migrate();
        }
        catch (Exception ex)
        {
            Views.ConfirmDialog.Info(null, "Impossible de se connecter à la base de données. Vérifiez SQL Server et la chaîne de connexion.\n\n" + ex.Message,
                "Erreur de démarrage", danger: true);
            Shutdown();
            return;
        }

        var login = new Views.LoginWindow();
        login.Show();
    }
}

