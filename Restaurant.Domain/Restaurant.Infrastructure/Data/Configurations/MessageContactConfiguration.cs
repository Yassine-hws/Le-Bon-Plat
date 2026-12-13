using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Restaurant.Domain.Entities;

namespace Restaurant.Infrastructure.Data.Configurations;

public class MessageContactConfiguration : IEntityTypeConfiguration<MessageContact>
{
    public void Configure(EntityTypeBuilder<MessageContact> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Nom).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Email).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Telephone).HasMaxLength(30);
        builder.Property(x => x.Sujet).HasMaxLength(150).IsRequired();
        builder.Property(x => x.Message).HasMaxLength(2000).IsRequired();
        builder.Property(x => x.Reponse).HasMaxLength(2000);
        builder.HasIndex(x => x.DateReception);
        builder.HasIndex(x => x.EstLu);
    }
}
