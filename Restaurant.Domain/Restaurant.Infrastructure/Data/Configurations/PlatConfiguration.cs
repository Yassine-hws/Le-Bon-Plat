using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Restaurant.Domain.Entities;

namespace Restaurant.Infrastructure.Data.Configurations;

public class PlatConfiguration : IEntityTypeConfiguration<Plat>
{
    public void Configure(EntityTypeBuilder<Plat> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Nom).HasMaxLength(150).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(1000);
        builder.Property(x => x.Prix).HasPrecision(10, 2);
        builder.Property(x => x.ImageUrl).HasMaxLength(500);
        builder.HasOne(x => x.Categorie)
            .WithMany(c => c.Plats)
            .HasForeignKey(x => x.CategorieId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.CategorieId, x.Nom });
    }
}
