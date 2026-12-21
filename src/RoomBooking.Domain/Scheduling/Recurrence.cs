using RoomBooking.Domain.Results;

namespace RoomBooking.Domain.Scheduling;

public static class Recurrence
{
    public static BookingError? TryWeekly(
        TimeSlot first, int occurrences, UniversityCalendar calendar, out IReadOnlyList<TimeSlot> slots)
    {
        slots = Array.Empty<TimeSlot>();
        if (occurrences <= 0)
            return BookingError.InvalidWeeks("Weeks must be at least 1");

        if (occurrences == 1)
        {
            slots = new[] { first };
            return null;
        }

        var localStart = calendar.ToLocal(first.Start);
        var localEnd = calendar.ToLocal(first.End);
        var lastBoundary = Math.Max(localStart.Ticks, localEnd.Ticks);
        if (occurrences - 1 > (DateTime.MaxValue.Ticks - lastBoundary) / (7 * TimeSpan.TicksPerDay))
            return BookingError.InvalidWeeks("Weeks is too large to represent the series");

        var result = new List<TimeSlot> { first };
        for (var index = 1; index < occurrences; index++)
        {
            var start = localStart.AddDays(7 * index);
            var end = localEnd.AddDays(7 * index);
            if (!calendar.TryToUtc(start, out var utcStart) || !calendar.TryToUtc(end, out var utcEnd)
                || utcStart >= utcEnd || calendar.HasInvalidLocalTime(start, end))
                return BookingError.InvalidLocalTime();

            result.Add(new TimeSlot(utcStart, utcEnd));
        }

        slots = result;
        return null;
    }
}
