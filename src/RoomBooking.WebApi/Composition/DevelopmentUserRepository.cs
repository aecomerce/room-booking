using RoomBooking.Application.Abstractions;
using RoomBooking.Domain.Users;

namespace RoomBooking.WebApi.Composition;

/// <summary>
/// Временное in-memory хранилище пользователей. Заменяется регистрацией
/// <c>AddRoomBooking</c>, когда появится Infrastructure.
/// </summary>
internal sealed class DevelopmentUserRepository : IUserRepository
{
    private readonly Dictionary<Guid, User> _users = new();

    public DevelopmentUserRepository(IEnumerable<User> users)
    {
        foreach (var user in users)
            _users[user.Id] = user;
    }

    public User? FindById(Guid userId) => _users.GetValueOrDefault(userId);
}
