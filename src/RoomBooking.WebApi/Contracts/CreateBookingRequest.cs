namespace RoomBooking.WebApi.Contracts;

/// <summary>
/// Запрос на бронирование. Start и End обязательны; Weeks - количество недель для серии
/// (null/1 = одиночная бронь).
/// </summary>
public sealed record CreateBookingRequest(DateTimeOffset? Start, DateTimeOffset? End, int? Weeks = null);
