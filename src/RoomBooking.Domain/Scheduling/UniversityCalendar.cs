namespace RoomBooking.Domain.Scheduling;

public sealed class UniversityCalendar(TimeZoneInfo zone)
{
    public string TimeZoneId => zone.Id;

    public DateTime ToLocal(DateTime utc)
    {
        if (utc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Expected UTC time", nameof(utc));

        return TimeZoneInfo.ConvertTimeFromUtc(utc, zone);
    }

    public bool TryToUtc(DateTime local, out DateTime utc)
    {
        local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        utc = default;
        return !zone.IsInvalidTime(local) && !zone.IsAmbiguousTime(local)
            && TryApplyOffset(local, zone.GetUtcOffset(local), out utc);
    }

    internal bool HasInvalidLocalTime(DateTime start, DateTime end)
    {
        // TimeZoneInfo offset changes have minute precision in duration.
        // Endpoints are checked separately, including the exclusive end of a booking.
        for (var local = start; end.Ticks - local.Ticks > TimeSpan.TicksPerMinute;)
        {
            local = local.AddMinutes(1);
            if (zone.IsInvalidTime(local) || zone.IsAmbiguousTime(local))
                return true;
        }

        return false;
    }

    public TimeSlot? GetDayPeriod(DateOnly day)
    {
        if (day == DateOnly.MaxValue)
            return null;

        return TryDayBoundary(day, out var start)
            && TryDayBoundary(day.AddDays(1), out var end)
            ? TimeSlot.TryCreate(start, end)
            : null;
    }

    private bool TryDayBoundary(DateOnly day, out DateTime utc)
    {
        var local = day.ToDateTime(TimeOnly.MinValue);
        if (zone.IsInvalidTime(local))
        {
            var before = local.Ticks;
            do
            {
                local = local.AddMinutes(1);
            } while (zone.IsInvalidTime(local));

            var after = local.Ticks;
            while (after - before > 1)
            {
                var middle = before + (after - before) / 2;
                if (zone.IsInvalidTime(new DateTime(middle)))
                    before = middle;
                else
                    after = middle;
            }

            local = new DateTime(after);
        }

        var offset = zone.IsAmbiguousTime(local)
            ? zone.GetAmbiguousTimeOffsets(local).Max()
            : zone.GetUtcOffset(local);
        return TryApplyOffset(local, offset, out utc);
    }

    private static bool TryApplyOffset(DateTime local, TimeSpan offset, out DateTime utc)
    {
        var ticks = local.Ticks - offset.Ticks;
        if (ticks < DateTime.MinValue.Ticks || ticks > DateTime.MaxValue.Ticks)
        {
            utc = default;
            return false;
        }

        utc = new DateTime(ticks, DateTimeKind.Utc);
        return true;
    }
}
