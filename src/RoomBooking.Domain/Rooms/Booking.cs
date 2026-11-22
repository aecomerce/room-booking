using RoomBooking.Domain.Scheduling;
using RoomBooking.Domain.Users;

namespace RoomBooking.Domain.Rooms;

/// <summary>
/// Бронь аудитории. Сущность: при переносе на другое время остаётся той же бронью.
/// Изменяется только через <see cref="Room"/>, который следит за отсутствием пересечений.
/// </summary>
public sealed class Booking
{
    public Booking(Guid id, Guid roomId, User owner, TimeSlot slot)
    {
        Id = id;
        RoomId = roomId;
        Owner = owner;
        Slot = slot;
    }

    public Guid Id { get; }
    public Guid RoomId { get; }
    public User Owner { get; }
    public TimeSlot Slot { get; private set; }

    public bool IsOwnedBy(User user) => Owner.Equals(user);

    internal void MoveTo(TimeSlot slot) => Slot = slot;

    public override bool Equals(object? obj) => obj is Booking other && Id == other.Id;

    public override int GetHashCode() => Id.GetHashCode();
}
