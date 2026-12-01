using RoomBooking.Application.Abstractions;
using RoomBooking.Domain.Rooms;

namespace RoomBooking.WebApi.Composition;

/// <summary>
/// Временная отправка уведомлений о вытеснении - пишет в лог.
/// Заменяется реализацией из Infrastructure.
/// </summary>
internal sealed class DevelopmentNotificationSender : INotificationSender
{
    private readonly ILogger<DevelopmentNotificationSender> _logger;

    public DevelopmentNotificationSender(ILogger<DevelopmentNotificationSender> logger)
    {
        _logger = logger;
    }

    public void NotifyDisplaced(Booking displacedBooking)
    {
        _logger.LogInformation(
            "Booking {BookingId} of user {UserName} was displaced",
            displacedBooking.Id,
            displacedBooking.Owner.Name);
    }
}
