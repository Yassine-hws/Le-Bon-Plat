using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Restaurant.Domain.Entities;

namespace Restaurant.Infrastructure.Data.Configurations;

public class EmployeConfiguration : IEntityTypeConfiguration<Employe>
{
    public void Configure(EntityTypeBuilder<Employe> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Nom).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Prenom).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Email).HasMaxLength(200).IsRequired();
        builder.HasIndex(x => x.Email);
        builder.Property(x => x.Telephone).HasMaxLength(30);
        builder.Property(x => x.Poste).HasMaxLength(100).IsRequired();
        builder.Property(x => x.IdentityUserId).HasMaxLength(450);
        builder.HasIndex(x => x.IdentityUserId);
    }
}
