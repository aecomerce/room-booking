namespace RoomBooking.Domain.Results;

public enum BookingErrorCode
{
    InvalidTimeRange,
    InPast,
    TooLong,
    WeekendNotAllowed,
    Overlap,
    BookingNotFound,
    NotOwner,
    RoomNotFound,
    UserNotFound,
    OutsideWorkingHours,
    InvalidWeeks,
    InvalidLocalTime,
    BookingStorageBusy
}
