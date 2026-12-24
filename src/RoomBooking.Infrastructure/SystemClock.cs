using RoomBooking.Application.Abstractions;

namespace RoomBooking.Infrastructure;

public sealed class SystemClock : IClock
{
    public DateTime UtcNow => DateTime.UtcNow;
}
