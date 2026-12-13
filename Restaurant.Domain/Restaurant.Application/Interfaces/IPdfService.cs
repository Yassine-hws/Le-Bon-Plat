using Restaurant.Domain.Entities;

namespace Restaurant.Application.Interfaces;

public interface IPdfService
{
    byte[] GenererBonReservation(Reservation reservation);
}
