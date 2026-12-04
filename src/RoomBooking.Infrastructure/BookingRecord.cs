using RoomBooking.Domain.Rooms;
using RoomBooking.Domain.Scheduling;

namespace RoomBooking.Infrastructure;

internal sealed class BookingRecord
{
    public Guid Id { get; set; }
    public Guid RoomId { get; set; }
    public Guid OwnerId { get; set; }
    public UserRecord Owner { get; set; } = null!;
    public DateTime Start { get; set; }
    public DateTime End { get; set; }

    public Booking ToBooking() => new(Id, RoomId, Owner.ToUser(), new TimeSlot(Start, End));
}
