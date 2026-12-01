namespace RoomBooking.WebApi.Contracts;

/// <summary>
/// Запрос на бронирование. <paramref name="Weeks"/> - количество недель для серии
/// (1 = одиночная бронь).
/// </summary>
public sealed record CreateBookingRequest(DateTime Start, DateTime End, int? Weeks = null);
