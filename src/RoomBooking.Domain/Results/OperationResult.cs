namespace RoomBooking.Domain.Results;

/// <summary>
/// Результат операции без возвращаемых данных: отмена, перенос.
/// </summary>
public sealed class OperationResult
{
    private OperationResult(BookingError? error)
    {
        Error = error;
    }

    public BookingError? Error { get; }
    public bool IsSuccess => Error is null;

    public static OperationResult Success() => new(null);

    public static OperationResult Failure(BookingError error) => new(error);
}
