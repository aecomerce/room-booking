using RoomBooking.Domain.Rooms;

namespace RoomBooking.Infrastructure;

internal sealed class RoomRecord
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public int Capacity { get; set; }
    public int Revision { get; set; }
    public List<BookingRecord> Bookings { get; } = new();

    public Room ToRoom() => new(Id, Name, Capacity, Bookings.Select(booking => booking.ToBooking()));
}
