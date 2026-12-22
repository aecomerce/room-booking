using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RoomBooking.Application.Notifications;
using RoomBooking.Domain.Users;

namespace RoomBooking.Infrastructure;

public sealed class RoomBookingDbContext : DbContext
{
    public RoomBookingDbContext(DbContextOptions<RoomBookingDbContext> options) : base(options)
    {
    }

    internal DbSet<RoomRecord> Rooms => Set<RoomRecord>();
    internal DbSet<UserRecord> Users => Set<UserRecord>();
    internal DbSet<DisplacementNotification> Notifications => Set<DisplacementNotification>();

    public void InitializeUtcStorage()
    {
        var connection = Database.GetDbConnection();
        var options = new SqliteConnectionStringBuilder(connection.ConnectionString);
        var isMemory = options.Mode == SqliteOpenMode.Memory || options.DataSource == ":memory:";
        if (!isMemory && File.Exists(connection.DataSource))
        {
            if (NeedsNotificationSchema(options))
                AddNotificationSchema();
            return;
        }

        Database.EnsureCreated();
        Database.OpenConnection();
        try
        {
            ValidateUtcSchema(connection);
        }
        finally
        {
            Database.CloseConnection();
        }
    }

    private static bool NeedsNotificationSchema(SqliteConnectionStringBuilder options)
    {
        options.Mode = SqliteOpenMode.ReadOnly;
        options.Pooling = false;
        using var readOnly = new SqliteConnection(options.ConnectionString);
        readOnly.Open();
        ValidateUtcSchema(readOnly);
        using var command = readOnly.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_schema WHERE type = 'table' AND name = 'Notifications'";
        return Convert.ToInt64(command.ExecuteScalar()) == 0;
    }

    private void AddNotificationSchema()
    {
        using var transaction = Database.BeginTransaction();
        Database.ExecuteSqlRaw("""
            CREATE TABLE IF NOT EXISTS Notifications (
                Id TEXT NOT NULL PRIMARY KEY,
                RecipientId TEXT NOT NULL,
                BookingId TEXT NOT NULL,
                RoomId TEXT NOT NULL,
                RoomName TEXT NOT NULL,
                StartUtcTicks INTEGER NOT NULL,
                EndUtcTicks INTEGER NOT NULL,
                Reason TEXT NOT NULL,
                CreatedUtcTicks INTEGER NOT NULL
            );
            CREATE INDEX IF NOT EXISTS IX_Notifications_RecipientId_CreatedUtcTicks
                ON Notifications (RecipientId, CreatedUtcTicks);
            """);
        transaction.Commit();
    }

    private static void ValidateUtcSchema(DbConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT COUNT(*) FROM pragma_table_info('BookingRecord')
            WHERE name IN ('StartUtcTicks', 'EndUtcTicks') AND type = 'INTEGER'
            """;
        if (Convert.ToInt64(command.ExecuteScalar()) != 2)
            throw new InvalidOperationException(
                "The SQLite database does not have the UTC schema. Configure a separate new database file.");
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var rooms = modelBuilder.Entity<RoomRecord>();
        rooms.Property(room => room.Revision).IsConcurrencyToken();
        rooms.HasMany(room => room.Bookings).WithOne().HasForeignKey(booking => booking.RoomId);
        var bookings = modelBuilder.Entity<BookingRecord>();
        bookings.Property(booking => booking.Start).HasColumnName("StartUtcTicks")
            .HasConversion(instant => instant.Ticks, ticks => new DateTime(ticks, DateTimeKind.Utc));
        bookings.Property(booking => booking.End).HasColumnName("EndUtcTicks")
            .HasConversion(instant => instant.Ticks, ticks => new DateTime(ticks, DateTimeKind.Utc));
        bookings.HasOne(booking => booking.Owner)
            .WithMany().HasForeignKey(booking => booking.OwnerId).OnDelete(DeleteBehavior.Restrict);

        var notifications = modelBuilder.Entity<DisplacementNotification>().ToTable("Notifications");
        notifications.HasIndex(notification => new { notification.RecipientId, notification.CreatedUtc })
            .HasDatabaseName("IX_Notifications_RecipientId_CreatedUtcTicks");
        notifications.Property(notification => notification.StartUtc).HasColumnName("StartUtcTicks")
            .HasConversion(instant => instant.Ticks, ticks => new DateTime(ticks, DateTimeKind.Utc));
        notifications.Property(notification => notification.EndUtc).HasColumnName("EndUtcTicks")
            .HasConversion(instant => instant.Ticks, ticks => new DateTime(ticks, DateTimeKind.Utc));
        notifications.Property(notification => notification.CreatedUtc).HasColumnName("CreatedUtcTicks")
            .HasConversion(instant => instant.Ticks, ticks => new DateTime(ticks, DateTimeKind.Utc));

        rooms.HasData(
            new RoomRecord { Id = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"), Name = "Р-301", Capacity = 30 },
            new RoomRecord { Id = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"), Name = "Р-302", Capacity = 24 },
            new RoomRecord { Id = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc"), Name = "Переговорка 1", Capacity = 8 },
            new RoomRecord { Id = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd"), Name = "Переговорка 2", Capacity = 6 });
        modelBuilder.Entity<UserRecord>().HasData(
            new UserRecord { Id = Guid.Parse("11111111-1111-1111-1111-111111111111"), Name = "Студент", Role = UserRole.Student },
            new UserRecord { Id = Guid.Parse("22222222-2222-2222-2222-222222222222"), Name = "Преподаватель", Role = UserRole.Teacher });
    }
}
