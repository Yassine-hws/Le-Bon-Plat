using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Restaurant.Domain.Entities;

namespace Restaurant.Infrastructure.Data.Configurations;

public class TableRestaurantConfiguration : IEntityTypeConfiguration<TableRestaurant>
{
    public void Configure(EntityTypeBuilder<TableRestaurant> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Numero).HasMaxLength(20).IsRequired();
        builder.HasIndex(x => x.Numero).IsUnique();
        builder.Property(x => x.Zone).HasMaxLength(100);
        builder.Property(x => x.Description).HasMaxLength(500);
        builder.Property(x => x.Capacite).IsRequired();
    }
}
