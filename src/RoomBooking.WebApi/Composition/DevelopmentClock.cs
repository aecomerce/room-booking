using RoomBooking.Application.Abstractions;

namespace RoomBooking.WebApi.Composition;

/// <summary>
/// Временные системные часы. Заменяются реализацией из Infrastructure.
/// </summary>
internal sealed class DevelopmentClock : IClock
{
    public DateTime Now => DateTime.Now;
}
