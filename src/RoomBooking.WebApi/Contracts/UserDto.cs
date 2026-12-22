using RoomBooking.Domain.Users;

namespace RoomBooking.WebApi.Contracts;

public sealed record UserDto(Guid Id, string Name, string Role)
{
    public static UserDto From(User user) => new(user.Id, user.Name, user.Role.ToString());
}
