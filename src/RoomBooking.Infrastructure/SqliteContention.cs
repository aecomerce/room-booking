using Microsoft.Data.Sqlite;
using RoomBooking.Application.Abstractions;

namespace RoomBooking.Infrastructure;

internal static class SqliteContention
{
    private const int Busy = 5;
    private const int LockedSharedCache = 262;

    public static bool IsTemporary(SqliteException error) =>
        error.SqliteErrorCode == Busy || error.SqliteExtendedErrorCode == LockedSharedCache;

    public static T Read<T>(Func<T> query)
    {
        try
        {
            return query();
        }
        catch (SqliteException ex) when (IsTemporary(ex))
        {
            throw new BookingWriteConflictException(ex);
        }
    }
}
