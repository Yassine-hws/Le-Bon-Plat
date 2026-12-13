using Restaurant.Domain.Entities;
using Restaurant.Domain.Enums;

namespace Restaurant.Application.Interfaces;

public interface IReservationService
{
    Task<bool> EstDisponibleAsync(int tableId, DateTime date, TimeSpan heureDebut, TimeSpan heureFin, int? reservationIdAExclure = null, CancellationToken ct = default);
    Task<Reservation> CreerReservationAsync(Reservation reservation, CancellationToken ct = default);
    Task<Reservation> ModifierReservationAsync(Reservation reservation, CancellationToken ct = default);
    Task<Reservation> ChangerStatutAsync(int reservationId, StatutReservation nouveauStatut, CancellationToken ct = default);
    Task<IReadOnlyList<TableRestaurant>> GetTablesDisponiblesAsync(DateTime date, TimeSpan heureDebut, TimeSpan heureFin, int nombrePersonnes, int? reservationIdAExclure = null, CancellationToken ct = default);
}
