namespace RoomBooking.WebApi.Contracts;

/// <summary>
/// Единый формат ошибки API. Code - код причины (имя BookingErrorCode для бизнес-отказов).
/// </summary>
public sealed record ErrorResponse(string Code, string Message);
