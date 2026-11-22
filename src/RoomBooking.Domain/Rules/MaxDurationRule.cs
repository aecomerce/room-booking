using RoomBooking.Domain.Results;

namespace RoomBooking.Domain.Rules;

public sealed class MaxDurationRule : IBookingRule
{
    private readonly TimeSpan _maxDuration;

    public MaxDurationRule(TimeSpan maxDuration)
    {
        if (maxDuration <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(maxDuration), "Must be positive");

        _maxDuration = maxDuration;
    }

    public BookingError? Check(BookingRequest request, DateTime now) =>
        request.Slot.Duration > _maxDuration ? BookingError.TooLong(_maxDuration) : null;
}
