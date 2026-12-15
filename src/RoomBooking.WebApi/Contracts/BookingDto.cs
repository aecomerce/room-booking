using RoomBooking.Domain.Rooms;

namespace RoomBooking.WebApi.Contracts;

/// <summary>
/// Публичное представление брони.
/// </summary>
public sealed record BookingDto(
    Guid Id,
    Guid RoomId,
    Guid UserId,
    string UserName,
    DateTime Start,
    DateTime End)
{
    public static BookingDto From(Booking booking) => new(
        booking.Id,
        booking.RoomId,
        booking.Owner.Id,
        booking.Owner.Name,
        booking.Slot.Start,
        booking.Slot.End);
}
