using RoomBooking.Application.Notifications;

namespace RoomBooking.WebApi.Contracts;

public sealed record NotificationDto(
    Guid Id, Guid DisplacedBookingId, Guid RoomId, string RoomName,
    string Reason, DateTime Start, DateTime End, DateTime CreatedAt)
{
    public static NotificationDto From(DisplacementNotification notification) =>
        new(notification.Id, notification.BookingId, notification.RoomId, notification.RoomName,
            notification.Reason, notification.StartUtc, notification.EndUtc, notification.CreatedUtc);
}
