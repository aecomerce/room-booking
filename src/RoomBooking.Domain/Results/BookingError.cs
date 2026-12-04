using RoomBooking.Domain.Scheduling;

namespace RoomBooking.Domain.Results;

/// <summary>
/// Причина, по которой операция отклонена. Это ожидаемый бизнес-отказ, а не сбой программы.
/// </summary>
public sealed record BookingError(BookingErrorCode Code, string Message)
{
    public static BookingError InvalidTimeRange(DateTime start, DateTime end) =>
        new(BookingErrorCode.InvalidTimeRange, $"End {end:g} must be after start {start:g}");

    public static BookingError InPast(TimeSlot slot) =>
        new(BookingErrorCode.InPast, $"Slot starting at {slot.Start:g} is in the past");

    public static BookingError TooLong(TimeSpan maxDuration) =>
        new(BookingErrorCode.TooLong, $"Booking must not be longer than {maxDuration}");

    public static BookingError WeekendNotAllowed() =>
        new(BookingErrorCode.WeekendNotAllowed, "Students cannot book rooms on weekends");

    public static BookingError OutsideWorkingHours(TimeSpan opensAt, TimeSpan closesAt) =>
        new(BookingErrorCode.OutsideWorkingHours,
            $"Booking must be within {opensAt:hh\\:mm}–{closesAt:hh\\:mm} on a single day");

    public static BookingError Overlap(TimeSlot occupied) =>
        new(BookingErrorCode.Overlap,
            $"Room is occupied from {occupied.Start:g} to {occupied.End:g}");

    public static BookingError BookingNotFound(Guid bookingId) =>
        new(BookingErrorCode.BookingNotFound, $"Booking {bookingId} not found");

    public static BookingError NotOwner(Guid bookingId) =>
        new(BookingErrorCode.NotOwner, $"Only the owner can change booking {bookingId}");

    public static BookingError RoomNotFound(Guid roomId) =>
        new(BookingErrorCode.RoomNotFound, $"Room {roomId} not found");

    public static BookingError UserNotFound(Guid userId) =>
        new(BookingErrorCode.UserNotFound, $"User {userId} not found");
}
