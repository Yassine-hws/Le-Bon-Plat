using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Restaurant.Domain.Entities;
using Restaurant.Infrastructure.Identity;

namespace Restaurant.Infrastructure.Data;

public class RestaurantDbContext : IdentityDbContext<ApplicationUser>
{
    public RestaurantDbContext(DbContextOptions<RestaurantDbContext> options) : base(options)
    {
    }

    public DbSet<Client> Clients => Set<Client>();
    public DbSet<Employe> Employes => Set<Employe>();
    public DbSet<TableRestaurant> TablesRestaurant => Set<TableRestaurant>();
    public DbSet<Reservation> Reservations => Set<Reservation>();
    public DbSet<Categorie> Categories => Set<Categorie>();
    public DbSet<Plat> Plats => Set<Plat>();
    public DbSet<Commande> Commandes => Set<Commande>();
    public DbSet<DetailCommande> DetailsCommande => Set<DetailCommande>();
    public DbSet<Paiement> Paiements => Set<Paiement>();
    public DbSet<MessageContact> MessagesContact => Set<MessageContact>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(RestaurantDbContext).Assembly);

        // Map Identity table names to French-friendly schema names (optional but keep default for simplicity)
        // Keep default Identity table names to avoid confusion.
    }
}
