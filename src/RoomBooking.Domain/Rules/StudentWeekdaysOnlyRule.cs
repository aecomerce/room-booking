using RoomBooking.Domain.Results;
using RoomBooking.Domain.Scheduling;
using RoomBooking.Domain.Users;

namespace RoomBooking.Domain.Rules;

public sealed class StudentWeekdaysOnlyRule(UniversityCalendar calendar) : IBookingRule
{
    public BookingError? Check(BookingRequest request, DateTime now)
    {
        if (request.User.Role != UserRole.Student)
            return null;

        var firstDay = DateOnly.FromDateTime(calendar.ToLocal(request.Slot.Start));
        var lastDay = DateOnly.FromDateTime(calendar.ToLocal(request.Slot.End.AddTicks(-1)));
        if (IsWeekend(firstDay.DayOfWeek) || IsWeekend(lastDay.DayOfWeek))
            return BookingError.WeekendNotAllowed();

        if (lastDay < firstDay)
            (firstDay, lastDay) = (lastDay, firstDay);

        var daysUntilSaturday = (int)DayOfWeek.Saturday - (int)firstDay.DayOfWeek;
        return lastDay.DayNumber - firstDay.DayNumber >= daysUntilSaturday
            ? BookingError.WeekendNotAllowed()
            : null;
    }

    private static bool IsWeekend(DayOfWeek day) =>
        day is DayOfWeek.Saturday or DayOfWeek.Sunday;
}
