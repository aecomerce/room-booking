using RoomBooking.Domain.Rooms;

namespace RoomBooking.WebApi.Contracts;

/// <summary>
/// Публичное представление аудитории. Доменный объект <see cref="Room"/> наружу не отдаётся.
/// </summary>
public sealed record RoomDto(Guid Id, string Name, int Capacity)
{
    public static RoomDto From(Room room) => new(room.Id, room.Name, room.Capacity);
}
