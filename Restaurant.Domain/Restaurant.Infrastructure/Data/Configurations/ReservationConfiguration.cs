using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Restaurant.Domain.Entities;

namespace Restaurant.Infrastructure.Data.Configurations;

public class ReservationConfiguration : IEntityTypeConfiguration<Reservation>
{
    public void Configure(EntityTypeBuilder<Reservation> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.CodeVerification).HasMaxLength(100).IsRequired();
        builder.HasIndex(x => x.CodeVerification).IsUnique();
        builder.Property(x => x.Notes).HasMaxLength(1000);
        builder.Property(x => x.Statut).HasConversion<int>();
        builder.HasOne(x => x.Client)
            .WithMany(c => c.Reservations)
            .HasForeignKey(x => x.ClientId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.TableRestaurant)
            .WithMany(t => t.Reservations)
            .HasForeignKey(x => x.TableRestaurantId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.TableRestaurantId, x.DateReservation, x.HeureDebut, x.HeureFin });
    }
}
