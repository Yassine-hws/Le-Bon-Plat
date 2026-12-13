using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Restaurant.Domain.Entities;

namespace Restaurant.Infrastructure.Data.Configurations;

public class ClientConfiguration : IEntityTypeConfiguration<Client>
{
    public void Configure(EntityTypeBuilder<Client> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Nom).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Prenom).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Telephone).HasMaxLength(30).IsRequired();
        builder.Property(x => x.Email).HasMaxLength(200).IsRequired();
        builder.HasIndex(x => x.Email);
        builder.Property(x => x.IdentityUserId).HasMaxLength(450);
        builder.HasIndex(x => x.IdentityUserId);
        builder.Property(x => x.EstActif).HasDefaultValue(true);
    }
}
