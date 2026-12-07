using RoomBooking.Domain.Results;

namespace RoomBooking.Domain.Rules;

public sealed class WorkingHoursRule : IBookingRule
{
    private static readonly TimeSpan OpensAt = TimeSpan.FromHours(8);
    private static readonly TimeSpan ClosesAt = TimeSpan.FromHours(22);

    public BookingError? Check(BookingRequest request, DateTime now)
    {
        var slot = request.Slot;
        return slot.Start.Date != slot.End.Date
            || slot.Start.TimeOfDay < OpensAt
            || slot.End.TimeOfDay > ClosesAt
            ? BookingError.OutsideWorkingHours(OpensAt, ClosesAt)
            : null;
    }
}
