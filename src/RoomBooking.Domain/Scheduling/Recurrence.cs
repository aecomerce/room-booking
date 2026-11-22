namespace RoomBooking.Domain.Scheduling;

public static class Recurrence
{
    private static readonly TimeSpan Week = TimeSpan.FromDays(7);

    /// <summary>
    /// Слоты «каждую неделю в то же время», начиная с первого.
    /// </summary>
    public static IReadOnlyList<TimeSlot> Weekly(TimeSlot first, int occurrences)
    {
        if (occurrences <= 0)
            throw new ArgumentOutOfRangeException(nameof(occurrences), "Must be positive");

        return Enumerable.Range(0, occurrences)
            .Select(index => first.ShiftBy(Week * index))
            .ToList();
    }
}
