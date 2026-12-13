using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Restaurant.Domain.Entities;

namespace Restaurant.Infrastructure.Data.Configurations;

public class PaiementConfiguration : IEntityTypeConfiguration<Paiement>
{
    public void Configure(EntityTypeBuilder<Paiement> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Montant).HasPrecision(10, 2);
        builder.Property(x => x.MoyenPaiement).HasConversion<int>();
        builder.Property(x => x.Statut).HasConversion<int>();
        builder.HasOne(x => x.Commande)
            .WithMany(c => c.Paiements)
            .HasForeignKey(x => x.CommandeId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
