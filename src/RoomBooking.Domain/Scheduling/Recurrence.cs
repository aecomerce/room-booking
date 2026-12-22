using RoomBooking.Domain.Results;

namespace RoomBooking.Domain.Scheduling;

public static class Recurrence
{
    public const int MaxWeeks = 52;

    public static BookingError? ValidateWeeks(int weeks) =>
        weeks is < 1 or > MaxWeeks ? BookingError.InvalidWeeks($"Weeks must be between 1 and {MaxWeeks}") : null;

    public static BookingError? TryWeekly(
        TimeSlot first, int occurrences, UniversityCalendar calendar, out IReadOnlyList<TimeSlot> slots)
    {
        slots = Array.Empty<TimeSlot>();
        var lengthError = ValidateWeeks(occurrences);
        if (lengthError is not null)
            return lengthError;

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
