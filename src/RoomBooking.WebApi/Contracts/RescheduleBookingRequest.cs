namespace RoomBooking.WebApi.Contracts;

/// <summary>
/// Запрос на перенос брони на другой интервал. Start и End обязательны.
/// </summary>
public sealed record RescheduleBookingRequest(DateTimeOffset? Start, DateTimeOffset? End);
