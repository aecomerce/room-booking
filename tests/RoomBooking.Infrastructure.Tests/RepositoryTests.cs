using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RoomBooking.Application.Abstractions;
using RoomBooking.Application.Bookings;
using RoomBooking.Domain.Rooms;
using RoomBooking.Domain.Rules;
using RoomBooking.Domain.Scheduling;
using RoomBooking.Domain.Users;

namespace RoomBooking.Infrastructure.Tests;

[TestFixture]
public class RepositoryTests
{
    private static readonly Guid StudentId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid TeacherId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid RoomId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly UniversityCalendar Calendar = new(TimeZoneInfo.FindSystemTimeZoneById("Asia/Yekaterinburg"));
    private static readonly DateTime Start = new(2026, 12, 2, 5, 0, 0, DateTimeKind.Utc);

    private SqliteConnection _connection = null!;
    private DbContextOptions<RoomBookingDbContext> _options = null!;

    [SetUp]
    public void SetUp()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _options = new DbContextOptionsBuilder<RoomBookingDbContext>().UseSqlite(_connection).Options;
        using var db = new RoomBookingDbContext(_options);
        db.Database.EnsureCreated();
    }

    [TearDown]
    public void TearDown() => _connection.Dispose();

    [Test]
    public void GetAll_LoadsSeedRoomsAndUsers()
    {
        using var db = new RoomBookingDbContext(_options);
        var rooms = new SqliteRoomRepository(db);
        var users = new SqliteUserRepository(db);

        Assert.That(rooms.GetAll(), Has.Count.EqualTo(4));
        Assert.That(users.FindById(StudentId)!.Role, Is.EqualTo(UserRole.Student));
        Assert.That(users.FindById(TeacherId)!.Role, Is.EqualTo(UserRole.Teacher));
        Assert.That(rooms.FindById(Guid.NewGuid()), Is.Null);
        Assert.That(users.FindById(Guid.NewGuid()), Is.Null);
    }

    [Test]
    public void BookWeekly_RestoresRoomWithBookingsAndOwners()
    {
        using var db = new RoomBookingDbContext(_options);
        var room = new Room(Guid.NewGuid(), "Р-401", 30);
        new SqliteRoomRepository(db).Save(room);
        var result = CreateService(db).BookWeekly(room.Id, StudentId, Start, Start.AddHours(1), 2);

        using var read = new RoomBookingDbContext(_options);
        var loaded = new SqliteRoomRepository(read).GetAll().Single(candidate => candidate.Id == room.Id);
        Assert.That(loaded.Name, Is.EqualTo(room.Name));
        Assert.That(loaded.Capacity, Is.EqualTo(room.Capacity));
        Assert.That(loaded.Bookings, Has.Count.EqualTo(2));
        foreach (var booking in loaded.Bookings)
        {
            var created = result.Created.Single(candidate => candidate.Id == booking.Id);
            Assert.That(booking.Slot, Is.EqualTo(created.Slot));
            Assert.That(booking.Owner.Id, Is.EqualTo(StudentId));
            Assert.That(booking.Owner.Name, Is.EqualTo("Студент"));
            Assert.That(booking.Owner.Role, Is.EqualTo(UserRole.Student));
        }
    }

    [Test]
    public void Cancel_RemovesOnlyCancelledBookingAfterReload()
    {
        using var db = new RoomBookingDbContext(_options);
        var service = CreateService(db);
        var series = service.BookWeekly(RoomId, StudentId, Start, Start.AddHours(1), 2);
        var cancelled = service.Cancel(RoomId, series.Created[0].Id, StudentId);

        using var read = new RoomBookingDbContext(_options);
        var room = new SqliteRoomRepository(read).FindById(RoomId)!;
        Assert.That(cancelled.IsSuccess, Is.True);
        Assert.That(room.Bookings.Select(booking => booking.Id), Is.EqualTo(new[] { series.Created[1].Id }));
    }

    [Test]
    public void Reschedule_PersistsNewSlotWithSameBookingId()
    {
        using var db = new RoomBookingDbContext(_options);
        var service = CreateService(db);
        var booking = service.Book(RoomId, StudentId, Start, Start.AddHours(1)).Created.Single();
        var moved = service.Reschedule(RoomId, booking.Id, StudentId, Start.AddHours(2), Start.AddHours(3));

        using var read = new RoomBookingDbContext(_options);
        var loaded = new SqliteRoomRepository(read).FindById(RoomId)!.Bookings.Single();
        Assert.That(moved.IsSuccess, Is.True);
        Assert.That(loaded.Id, Is.EqualTo(booking.Id));
        Assert.That(loaded.Slot.Start, Is.EqualTo(Start.AddHours(2)));
        Assert.That(loaded.Slot.End, Is.EqualTo(Start.AddHours(3)));
    }

    [Test]
    public void Save_RejectsStaleRoomAndPreservesNewBooking()
    {
        using var db = new RoomBookingDbContext(_options);
        var rooms = new SqliteRoomRepository(db);
        var staleRoom = rooms.FindById(RoomId)!;

        using var other = new RoomBookingDbContext(_options);
        var booked = CreateService(other).Book(RoomId, TeacherId, Start, Start.AddHours(1));

        Assert.Throws<DbUpdateConcurrencyException>(() => rooms.Save(staleRoom));
        Assert.That(rooms.FindById(RoomId)!.Bookings.Single().Id, Is.EqualTo(booked.Created.Single().Id));
    }

    [Test]
    public void UtcFile_RestoresExactTicksAndKindAfterReopen()
    {
        var directory = Directory.CreateTempSubdirectory("room-utc-test-");
        try
        {
            var path = Path.Combine(directory.FullName, "new-utc.db");
            var options = new DbContextOptionsBuilder<RoomBookingDbContext>()
                .UseSqlite(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString()).Options;
            var start = Start.AddTicks(7);
            var end = start.AddHours(1);
            Guid bookingId;
            using (var initial = new RoomBookingDbContext(options))
            {
                initial.InitializeUtcStorage();
                bookingId = CreateService(initial).Book(RoomId, StudentId, start, end).Created.Single().Id;
            }

            using var reopened = new RoomBookingDbContext(options);
            reopened.InitializeUtcStorage();
            var booking = new SqliteRoomRepository(reopened).FindById(RoomId)!.Bookings.Single();
            Assert.That(booking.Id, Is.EqualTo(bookingId));
            Assert.That(booking.Slot.Start.Ticks, Is.EqualTo(start.Ticks));
            Assert.That(booking.Slot.End.Ticks, Is.EqualTo(end.Ticks));
            Assert.That(booking.Slot.Start.Kind, Is.EqualTo(DateTimeKind.Utc));
            Assert.That(booking.Slot.End.Kind, Is.EqualTo(DateTimeKind.Utc));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Test]
    public void LegacyFile_IsRejectedWithoutChangingItsBytes()
    {
        var directory = Directory.CreateTempSubdirectory("room-legacy-test-");
        try
        {
            var path = Path.Combine(directory.FullName, "legacy.db");
            var connectionString = new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString();
            using (var connection = new SqliteConnection(connectionString))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = """
                    CREATE TABLE BookingRecord (Start TEXT, End TEXT);
                    INSERT INTO BookingRecord VALUES ('2026-12-02 10:00:00', '2026-12-02 11:00:00');
                    """;
                command.ExecuteNonQuery();
            }

            var before = File.ReadAllBytes(path);
            var options = new DbContextOptionsBuilder<RoomBookingDbContext>().UseSqlite(connectionString).Options;
            using var database = new RoomBookingDbContext(options);
            Assert.That(() => database.InitializeUtcStorage(), Throws.InvalidOperationException.With.Message.Contains("UTC schema"));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(before));
            Assert.That(directory.GetFiles().Select(file => file.Name), Is.EqualTo(new[] { "legacy.db" }));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static BookingService CreateService(RoomBookingDbContext db) =>
        new(new SqliteRoomRepository(db), new SqliteUserRepository(db),
            new FixedClock(), new Notifications(), BookingPolicy.CreateDefault(Calendar), Calendar);

    private sealed class FixedClock : IClock
    {
        public DateTime UtcNow => Start.AddDays(-1);
    }

    private sealed class Notifications : INotificationSender
    {
        public void NotifyDisplaced(Booking displacedBooking) => Assert.Fail("Unexpected displacement");
    }
}
