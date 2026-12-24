namespace RoomBooking.Application.Abstractions;

/// <summary>
/// Источник текущего времени. Нужен, чтобы в тестах подставлять фиксированные часы.
/// </summary>
public interface IClock
{
    DateTime UtcNow { get; }
}
