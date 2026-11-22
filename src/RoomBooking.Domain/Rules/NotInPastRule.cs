using RoomBooking.Domain.Results;

namespace RoomBooking.Domain.Rules;

public sealed class NotInPastRule : IBookingRule
{
    public BookingError? Check(BookingRequest request, DateTime now) =>
        request.Slot.Start < now ? BookingError.InPast(request.Slot) : null;
}
