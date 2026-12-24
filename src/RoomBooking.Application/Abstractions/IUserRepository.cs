using RoomBooking.Domain.Users;

namespace RoomBooking.Application.Abstractions;

public interface IUserRepository
{
    User? FindById(Guid userId);
    IReadOnlyList<User> GetAll();
}
