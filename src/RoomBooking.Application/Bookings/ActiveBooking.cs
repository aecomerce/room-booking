namespace RoomBooking.Application.Bookings;

public sealed record ActiveBooking(Guid Id, Guid RoomId, string RoomName, DateTime Start, DateTime End);
