using Microsoft.Data.Sqlite;

namespace RoomBooking.Infrastructure;

internal static class SqliteContention
{
    private const int Busy = 5;
    private const int LockedSharedCache = 262;

    public static bool IsTemporary(SqliteException error) =>
        error.SqliteErrorCode == Busy || error.SqliteExtendedErrorCode == LockedSharedCache;
}
