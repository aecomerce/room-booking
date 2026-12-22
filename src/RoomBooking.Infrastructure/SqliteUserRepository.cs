using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RoomBooking.Application.Abstractions;
using RoomBooking.Domain.Users;

namespace RoomBooking.Infrastructure;

public sealed class SqliteUserRepository : IUserRepository
{
    private readonly RoomBookingDbContext _db;

    public SqliteUserRepository(RoomBookingDbContext db) => _db = db;

    public User? FindById(Guid userId)
    {
        try
        {
            return _db.Users.AsNoTracking().SingleOrDefault(user => user.Id == userId)?.ToUser();
        }
        catch (SqliteException ex) when (SqliteContention.IsTemporary(ex))
        {
            throw new BookingWriteConflictException(ex);
        }
    }
}
