namespace RoomBooking.Application.Abstractions;

public sealed class BookingWriteConflictException(Exception cause)
    : Exception("Booking storage was changed or is temporarily busy", cause);
