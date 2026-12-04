using RoomBooking.Domain.Users;

namespace RoomBooking.Infrastructure;

internal sealed class UserRecord
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public UserRole Role { get; set; }

    public User ToUser() => new(Id, Name, Role);
}
