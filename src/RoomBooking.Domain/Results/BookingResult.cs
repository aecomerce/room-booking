using RoomBooking.Domain.Rooms;

namespace RoomBooking.Domain.Results;

/// <summary>
/// Результат бронирования: созданные брони и брони, вытесненные из-за приоритета.
/// </summary>
public sealed class BookingResult
{
    private BookingResult(
        BookingError? error,
        IReadOnlyList<Booking> created,
        IReadOnlyList<Booking> displaced)
    {
        Error = error;
        Created = created;
        Displaced = displaced;
    }

    public BookingError? Error { get; }
    public bool IsSuccess => Error is null;
    public IReadOnlyList<Booking> Created { get; }
    public IReadOnlyList<Booking> Displaced { get; }

    public static BookingResult Success(
        IReadOnlyList<Booking> created,
        IReadOnlyList<Booking> displaced) =>
        new(null, created, displaced);

    public static BookingResult Failure(BookingError error) =>
        new(error, Array.Empty<Booking>(), Array.Empty<Booking>());
}
