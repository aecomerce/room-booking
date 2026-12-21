using RoomBooking.Domain.Results;
using RoomBooking.Domain.Scheduling;

namespace RoomBooking.Domain.Rules;

public sealed class WorkingHoursRule(UniversityCalendar calendar) : IBookingRule
{
    private static readonly TimeSpan OpensAt = TimeSpan.FromHours(8);
    private static readonly TimeSpan ClosesAt = TimeSpan.FromHours(22);

    public BookingError? Check(BookingRequest request, DateTime now)
    {
        var start = calendar.ToLocal(request.Slot.Start);
        var end = calendar.ToLocal(request.Slot.End);
        return start.Date != end.Date
            || start.TimeOfDay < OpensAt
            || end.TimeOfDay > ClosesAt
            ? BookingError.OutsideWorkingHours(OpensAt, ClosesAt)
            : null;
    }
}
