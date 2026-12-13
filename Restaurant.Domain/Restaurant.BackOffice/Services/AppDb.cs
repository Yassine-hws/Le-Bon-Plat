using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.Infrastructure.Data;

namespace Restaurant.BackOffice.Services;

public static class AppDb
{
    public static RestaurantDbContext CreateContext()
    {
        var scope = App.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RestaurantDbContext>();
        // Detach context from scope disposal by returning a standalone context
        // Simpler: create new directly
        var conn = App.Configuration.GetConnectionString("DefaultConnection")
            ?? "Server=.\\SQLEXPRESS;Database=RestaurantDb;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True";
        var options = new DbContextOptionsBuilder<RestaurantDbContext>()
            .UseSqlServer(conn)
            .Options;
        return new RestaurantDbContext(options);
    }
}
