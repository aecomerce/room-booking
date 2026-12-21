using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RoomBooking.Domain.Users;

namespace RoomBooking.Infrastructure;

public sealed class RoomBookingDbContext : DbContext
{
    public RoomBookingDbContext(DbContextOptions<RoomBookingDbContext> options) : base(options)
    {
    }

    internal DbSet<RoomRecord> Rooms => Set<RoomRecord>();
    internal DbSet<UserRecord> Users => Set<UserRecord>();

    public void InitializeUtcStorage()
    {
        var connection = Database.GetDbConnection();
        var options = new SqliteConnectionStringBuilder(connection.ConnectionString);
        var isMemory = options.Mode == SqliteOpenMode.Memory || options.DataSource == ":memory:";
        if (!isMemory && File.Exists(connection.DataSource))
        {
            options.Mode = SqliteOpenMode.ReadOnly;
            options.Pooling = false;
            using var readOnly = new SqliteConnection(options.ConnectionString);
            readOnly.Open();
            ValidateUtcSchema(readOnly);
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
