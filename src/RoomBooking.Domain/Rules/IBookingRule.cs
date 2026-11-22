using RoomBooking.Domain.Results;

namespace RoomBooking.Domain.Rules;

/// <summary>
/// Настраиваемое правило бронирования. Возвращает причину отказа или null, если правило соблюдено.
/// </summary>
public interface IBookingRule
{
    BookingError? Check(BookingRequest request, DateTime now);
}
