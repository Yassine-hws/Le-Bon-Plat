using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Restaurant.Domain.Entities;

namespace Restaurant.Infrastructure.Data.Configurations;

public class DetailCommandeConfiguration : IEntityTypeConfiguration<DetailCommande>
{
    public void Configure(EntityTypeBuilder<DetailCommande> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.PrixUnitaire).HasPrecision(10, 2);
        builder.Property(x => x.SousTotal).HasPrecision(10, 2);
        builder.HasOne(x => x.Commande)
            .WithMany(c => c.Details)
            .HasForeignKey(x => x.CommandeId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(x => x.Plat)
            .WithMany(p => p.DetailsCommande)
            .HasForeignKey(x => x.PlatId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
