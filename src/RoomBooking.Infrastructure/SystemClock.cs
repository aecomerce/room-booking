using RoomBooking.Application.Abstractions;

namespace RoomBooking.Infrastructure;

public sealed class SystemClock : IClock
{
    public DateTime Now => DateTime.Now;
}
