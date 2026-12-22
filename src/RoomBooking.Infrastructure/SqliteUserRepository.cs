using Microsoft.EntityFrameworkCore;
using RoomBooking.Application.Abstractions;
using RoomBooking.Domain.Users;

namespace RoomBooking.Infrastructure;

public sealed class SqliteUserRepository : IUserRepository
{
    private readonly RoomBookingDbContext _db;

    public SqliteUserRepository(RoomBookingDbContext db) => _db = db;

    public User? FindById(Guid userId) => SqliteContention.Read(() =>
        _db.Users.AsNoTracking().SingleOrDefault(user => user.Id == userId)?.ToUser());

    public IReadOnlyList<User> GetAll() => SqliteContention.Read(() =>
        _db.Users.AsNoTracking().AsEnumerable().Select(user => user.ToUser()).ToList());
}
