namespace RoomBooking.Domain.Scheduling;

/// <summary>
/// Полуоткрытый интервал времени [Start, End). Объект-значение.
/// </summary>
public sealed record TimeSlot
{
    public TimeSlot(DateTime start, DateTime end)
    {
        if (end <= start)
            throw new ArgumentException($"Slot end {end} must be after start {start}", nameof(end));

        Start = start;
        End = end;
    }

    public DateTime Start { get; }
    public DateTime End { get; }
    public TimeSpan Duration => End - Start;

    /// <summary>
    /// Создаёт интервал или возвращает null, если конец не позже начала.
    /// Для данных, пришедших от пользователя, где неверный ввод — ожидаемая ситуация.
    /// </summary>
    public static TimeSlot? TryCreate(DateTime start, DateTime end) =>
        end > start ? new TimeSlot(start, end) : null;

    /// <summary>
    /// Интервалы, идущие впритык (10:00–12:00 и 12:00–14:00), не пересекаются.
    /// </summary>
    public bool Overlaps(TimeSlot other) => Start < other.End && other.Start < End;

    public TimeSlot ShiftBy(TimeSpan offset) => new(Start + offset, End + offset);

    public IEnumerable<DayOfWeek> GetCoveredDays()
    {
        var lastMoment = End.AddTicks(-1);
        for (var day = Start.Date; day <= lastMoment.Date; day = day.AddDays(1))
            yield return day.DayOfWeek;
    }
}
