namespace RoomBooking.Application.Notifications;

public sealed record DisplacementNotification(
    Guid Id,
    Guid RecipientId,
    Guid BookingId,
    Guid RoomId,
    string RoomName,
    DateTime StartUtc,
    DateTime EndUtc,
    string Reason,
    DateTime CreatedUtc);
