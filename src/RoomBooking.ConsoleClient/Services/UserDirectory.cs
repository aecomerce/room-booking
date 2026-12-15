using RoomBooking.Application.Abstractions;
using RoomBooking.Domain.Users;

namespace RoomBooking.ConsoleClient.Services
{
    public sealed class UserDirectory
    {
        private static readonly Guid[] KnownUserIds =
        [
            Guid.Parse("11111111-1111-1111-1111-111111111111"),
            Guid.Parse("22222222-2222-2222-2222-222222222222")
        ];

        private readonly IUserRepository _users;

        public UserDirectory(IUserRepository users) => _users = users;

        public IReadOnlyList<User> GetAvailableUsers() =>
            KnownUserIds
                .Select(id => _users.FindById(id))
                .Where(user => user is not null)
                .Cast<User>()
                .ToList();
    }
}
