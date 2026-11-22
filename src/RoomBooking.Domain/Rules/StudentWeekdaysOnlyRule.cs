using RoomBooking.Domain.Results;
using RoomBooking.Domain.Users;

namespace RoomBooking.Domain.Rules;

public sealed class StudentWeekdaysOnlyRule : IBookingRule
{
    public BookingError? Check(BookingRequest request, DateTime now)
    {
        if (request.User.Role != UserRole.Student)
            return null;

        return request.Slot.GetCoveredDays().Any(IsWeekend)
            ? BookingError.WeekendNotAllowed()
            : null;
    }

    private static bool IsWeekend(DayOfWeek day) =>
        day is DayOfWeek.Saturday or DayOfWeek.Sunday;
}
