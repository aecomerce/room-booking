using RoomBooking.Application.Abstractions;
using RoomBooking.Application.Notifications;
using RoomBooking.Domain.Rooms;
using RoomBooking.Domain.Users;

namespace RoomBooking.Application.Tests;

internal sealed class InMemoryRoomRepository : IRoomRepository
{
    private readonly Dictionary<Guid, Room> _rooms = new();

    public int SaveCount { get; private set; }

    public void Add(Room room) => _rooms[room.Id] = room;

    public Room? FindById(Guid roomId) => _rooms.GetValueOrDefault(roomId);

    public IReadOnlyList<Room> GetAll() => _rooms.Values.ToList();

    public void Save(Room room)
    {
        _rooms[room.Id] = room;
        SaveCount++;
    }

    public void Save(Room room, IReadOnlyList<DisplacementNotification> notifications) => Save(room);
}

internal sealed class InMemoryUserRepository : IUserRepository
{
    private readonly Dictionary<Guid, User> _users = new();

    public void Add(User user) => _users[user.Id] = user;

    public User? FindById(Guid userId) => _users.GetValueOrDefault(userId);
}

internal sealed class FixedClock : IClock
{
    public FixedClock(DateTime now)
    {
        UtcNow = now;
    }

    public DateTime UtcNow { get; }
}

internal sealed class RecordingNotificationSender : INotificationSender
{
    private readonly List<Booking> _notified = new();

    public IReadOnlyList<Booking> Notified => _notified;

    public void NotifyDisplaced(Booking displacedBooking) => _notified.Add(displacedBooking);
}
