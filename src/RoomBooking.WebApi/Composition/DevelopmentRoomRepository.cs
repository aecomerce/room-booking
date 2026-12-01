using RoomBooking.Application.Abstractions;
using RoomBooking.Domain.Rooms;

namespace RoomBooking.WebApi.Composition;

/// <summary>
/// Временное in-memory хранилище аудиторий, чтобы веб API работал до появления
/// настоящего хранилища в Infrastructure. Будет заменено регистрацией
/// <c>AddRoomBooking</c> (задача участника 4).
/// </summary>
internal sealed class DevelopmentRoomRepository : IRoomRepository
{
    private readonly Dictionary<Guid, Room> _rooms = new();

    public DevelopmentRoomRepository(IEnumerable<Room> rooms)
    {
        foreach (var room in rooms)
            _rooms[room.Id] = room;
    }

    public Room? FindById(Guid roomId) => _rooms.GetValueOrDefault(roomId);

    public IReadOnlyList<Room> GetAll() => _rooms.Values.ToList();

    public void Save(Room room) => _rooms[room.Id] = room;
}
