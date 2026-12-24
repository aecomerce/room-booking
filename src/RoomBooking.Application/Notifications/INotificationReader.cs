namespace RoomBooking.Application.Notifications;

public interface INotificationReader
{
    IReadOnlyList<DisplacementNotification> GetForUser(Guid userId);
}
