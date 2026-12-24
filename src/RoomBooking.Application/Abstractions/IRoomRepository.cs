using RoomBooking.Application.Notifications;
using RoomBooking.Application.Bookings;
using RoomBooking.Domain.Rooms;

namespace RoomBooking.Application.Abstractions;

/// <summary>
/// Хранилище аудиторий. Аудитория загружается и сохраняется целиком, вместе со своими бронями.
/// </summary>
public interface IRoomRepository
{
    Room? FindById(Guid roomId);
    IReadOnlyList<Room> GetAll();
    IReadOnlyList<ActiveBooking> GetActiveBookings(Guid userId, DateTime utcNow);
    void Save(Room room);

    /// <summary>Атомарно сохраняет аудиторию и уведомления. Конфликт требует повторного чтения.</summary>
    void Save(Room room, IReadOnlyList<DisplacementNotification> notifications);
}
