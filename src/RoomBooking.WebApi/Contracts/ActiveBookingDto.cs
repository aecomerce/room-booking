using RoomBooking.Application.Bookings;

namespace RoomBooking.WebApi.Contracts;

public sealed record ActiveBookingDto(Guid Id, Guid RoomId, string RoomName, DateTime Start, DateTime End)
{
    public static ActiveBookingDto From(ActiveBooking booking) =>
        new(booking.Id, booking.RoomId, booking.RoomName, booking.Start, booking.End);
}
