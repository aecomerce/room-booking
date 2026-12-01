namespace RoomBooking.WebApi.Contracts;

/// <summary>
/// Занятость аудитории на выбранный день.
/// </summary>
public sealed record RoomScheduleDto(Guid RoomId, DateOnly Date, IReadOnlyList<BookingDto> Bookings);
