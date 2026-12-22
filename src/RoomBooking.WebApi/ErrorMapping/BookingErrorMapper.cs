using RoomBooking.Domain.Results;

namespace RoomBooking.WebApi.ErrorMapping;

/// <summary>
/// Единственное место перевода кодов ошибок предметной области в HTTP-статусы.
/// Таблица соответствия - в docs/requirements.md.
/// </summary>
public static class BookingErrorMapper
{
    public static int ToStatusCode(BookingErrorCode code) => code switch
    {
        BookingErrorCode.InvalidWeeks or BookingErrorCode.InvalidTimeRange => StatusCodes.Status400BadRequest,
        BookingErrorCode.InPast => StatusCodes.Status422UnprocessableEntity,
        BookingErrorCode.TooLong => StatusCodes.Status422UnprocessableEntity,
        BookingErrorCode.WeekendNotAllowed => StatusCodes.Status422UnprocessableEntity,
        BookingErrorCode.InvalidLocalTime or BookingErrorCode.OutsideWorkingHours => StatusCodes.Status422UnprocessableEntity,
        BookingErrorCode.Overlap => StatusCodes.Status409Conflict,
        BookingErrorCode.BookingStorageBusy => StatusCodes.Status503ServiceUnavailable,
        BookingErrorCode.NotOwner => StatusCodes.Status403Forbidden,
        BookingErrorCode.BookingNotFound or
        BookingErrorCode.RoomNotFound or
        BookingErrorCode.UserNotFound => StatusCodes.Status404NotFound,
        _ => StatusCodes.Status500InternalServerError
    };
}
