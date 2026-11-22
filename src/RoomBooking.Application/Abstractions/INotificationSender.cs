using RoomBooking.Domain.Rooms;

namespace RoomBooking.Application.Abstractions;

public interface INotificationSender
{
    /// <summary>
    /// Сообщить владельцу, что его бронь вытеснена бронью с более высоким приоритетом.
    /// </summary>
    void NotifyDisplaced(Booking displacedBooking);
}
