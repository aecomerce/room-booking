using RoomBooking.Domain.Results;

namespace RoomBooking.Domain.Rules;

/// <summary>
/// Набор правил, которые проверяются перед каждым бронированием.
/// Состав правил задаётся при сборке приложения, а не зашит в модель.
/// </summary>
public sealed class BookingPolicy
{
    public static readonly TimeSpan DefaultMaxDuration = TimeSpan.FromHours(3);

    private readonly IReadOnlyList<IBookingRule> _rules;

    public BookingPolicy(IEnumerable<IBookingRule> rules)
    {
        _rules = rules.ToList();
    }

    public static BookingPolicy CreateDefault() =>
        new(new IBookingRule[]
        {
            new NotInPastRule(),
            new MaxDurationRule(DefaultMaxDuration),
            new StudentWeekdaysOnlyRule(),
            new WorkingHoursRule()
        });

    /// <summary>
    /// Первое нарушенное правило или null, если запрос допустим.
    /// </summary>
    public BookingError? Check(BookingRequest request, DateTime now)
    {
        foreach (var rule in _rules)
        {
            var error = rule.Check(request, now);
            if (error is not null)
                return error;
        }

        return null;
    }
}
