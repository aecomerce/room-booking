using Microsoft.EntityFrameworkCore;
using RoomBooking.Application.Notifications;

namespace RoomBooking.Infrastructure;

internal sealed class SqliteNotificationReader(RoomBookingDbContext db) : INotificationReader
{
    public IReadOnlyList<DisplacementNotification> GetForUser(Guid userId) => SqliteContention.Read(() =>
        db.Notifications.AsNoTracking()
            .Where(notification => notification.RecipientId == userId)
            .OrderByDescending(notification => notification.CreatedUtc)
            .ThenBy(notification => notification.Id)
            .ToList());
}
