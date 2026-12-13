using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Restaurant.Domain.Entities;

namespace Restaurant.Infrastructure.Data.Configurations;

public class CategorieConfiguration : IEntityTypeConfiguration<Categorie>
{
    public void Configure(EntityTypeBuilder<Categorie> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Nom).HasMaxLength(100).IsRequired();
        builder.HasIndex(x => x.Nom).IsUnique();
        builder.Property(x => x.Description).HasMaxLength(500);
    }
}
