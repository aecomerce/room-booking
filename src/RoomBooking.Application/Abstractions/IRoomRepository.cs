using RoomBooking.Domain.Rooms;

namespace RoomBooking.Application.Abstractions;

/// <summary>
/// Хранилище аудиторий. Аудитория загружается и сохраняется целиком, вместе со своими бронями.
/// </summary>
public interface IRoomRepository
{
    Room? FindById(Guid roomId);
    IReadOnlyList<Room> GetAll();
    void Save(Room room);
}
