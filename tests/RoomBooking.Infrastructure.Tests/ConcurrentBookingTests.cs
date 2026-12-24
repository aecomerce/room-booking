using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RoomBooking.Application.Abstractions;
using RoomBooking.Application.Bookings;
using RoomBooking.Application.Notifications;
using RoomBooking.Domain.Results;
using RoomBooking.Domain.Rooms;
using RoomBooking.Domain.Rules;
using RoomBooking.Domain.Scheduling;

namespace RoomBooking.Infrastructure.Tests;

[TestFixture]
public sealed class ConcurrentBookingTests
{
    private static readonly Guid RoomId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid OtherRoomId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid Student = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Teacher = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly DateTime Start = new DateTime(2026, 12, 2, 5, 0, 0, DateTimeKind.Utc).AddTicks(7);
    private static readonly UniversityCalendar Calendar = new(TimeZoneInfo.FindSystemTimeZoneById("Asia/Yekaterinburg"));

    private DirectoryInfo _directory = null!;
    private string _connectionString = null!;
    private DbContextOptions<RoomBookingDbContext> _options = null!;

    [SetUp]
    public void CreateDatabase()
    {
        _directory = Directory.CreateTempSubdirectory("room-mvp03-test-");
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(_directory.FullName, "booking.db"),
            Pooling = false,
            DefaultTimeout = 1
        }.ConnectionString;
        _options = new DbContextOptionsBuilder<RoomBookingDbContext>().UseSqlite(_connectionString).Options;
        using var db = new RoomBookingDbContext(_options);
        db.InitializeUtcStorage();
    }

    [TearDown]
    public void RemoveDatabase() => _directory.Delete(recursive: true);

    [TestCase(false, 0, 1, 1)]
    [TestCase(false, 1, 1, 2)]
    [TestCase(true, 0, 1, 2)]
    [TestCase(false, 0, 2, 1)]
    public async Task ConcurrentPosts_UseTwoSnapshotsAndSaveOnlyValidOperations(
        bool differentRooms, int startOffset, int weeks, int expectedSuccesses)
    {
        using var barrier = new Barrier(2);
        var first = Run(Book(RoomId, Student, Start, weeks), barrier);
        var second = Run(Book(differentRooms ? OtherRoomId : RoomId, Student, Start.AddHours(startOffset), weeks), barrier);
        var results = await Task.WhenAll(first, second);

        Assert.That(results.Count(result => result.IsSuccess), Is.EqualTo(expectedSuccesses));
        Assert.That(results.Where(result => !result.IsSuccess).Select(result => result.Error!.Code),
            Is.All.EqualTo(BookingErrorCode.Overlap));
        using var read = new RoomBookingDbContext(_options);
        var bookings = new SqliteRoomRepository(read).GetAll().SelectMany(room => room.Bookings);
        Assert.That(bookings.Select(booking => booking.Id),
            Is.EquivalentTo(results.SelectMany(result => result.Created).Select(booking => booking.Id)));
        Assert.That(bookings.Count(), Is.EqualTo(expectedSuccesses * weeks));
        Assert.That(ReadNotifications(Student), Is.Empty);
    }

    [Test]
    public async Task ConcurrentPriority_KeepsTeacherAndNotifiesOnlyForCommittedDisplacement()
    {
        using var barrier = new Barrier(2);
        var student = Run(Book(RoomId, Student, Start, 1), barrier);
        var teacher = Run(Book(RoomId, Teacher, Start, 1), barrier);
        await Task.WhenAll(student, teacher);

        Assert.That(teacher.Result.IsSuccess, Is.True);
        Assert.That(student.Result.Error?.Code, Is.EqualTo(student.Result.IsSuccess ? null : BookingErrorCode.Overlap));
        Assert.That(ReadRoom().Bookings.Single().Owner.Id, Is.EqualTo(Teacher));
        var notices = ReadNotifications(Student);
        Assert.That(notices.Select(notice => notice.BookingId), Is.EqualTo(student.Result.Created.Select(booking => booking.Id)));
        Assert.That(ReadNotifications(Teacher), Is.Empty);
    }

    [Test]
    public void ConcurrentSeries_RetriesEverySlotAndDiscardsUncommittedDisplacement()
    {
        using var db = new RoomBookingDbContext(_options);
        using var other = new RoomBookingDbContext(_options);
        var student = BookWith(CreateService(other), RoomId, Student, Start, 1).Created.Single();
        var rooms = new InterleavedRepository(db, () =>
            Assert.That(BookWith(CreateService(other), RoomId, Teacher, Start.AddDays(7), 1).IsSuccess, Is.True));

        var result = BookWith(CreateService(db, rooms), RoomId, Teacher, Start, 3);

        Assert.That(result.Error?.Code, Is.EqualTo(BookingErrorCode.Overlap));
        Assert.That(rooms.Conflicts, Is.EqualTo(1));
        Assert.That(ReadRoom().Bookings.Select(booking => booking.Owner.Id), Is.EquivalentTo(new[] { Student, Teacher }));
        Assert.That(ReadRoom().Bookings.Any(booking => booking.Id == student.Id), Is.True);
        Assert.That(ReadNotifications(Student), Is.Empty);
    }

    [Test]
    public void ConcurrentDisplacement_RebuildsNotificationsAndStoresAllActualDisplacementsOnce()
    {
        using var db = new RoomBookingDbContext(_options);
        using var other = new RoomBookingDbContext(_options);
        var otherService = CreateService(other);
        var original = BookWith(otherService, RoomId, Student, Start, 1).Created.Single();
        var rooms = new InterleavedRepository(db, () =>
            Assert.That(BookWith(otherService, RoomId, Student, Start.AddDays(7), 1).IsSuccess, Is.True));
        var sender = new RecordingSender(() => ReadNotifications(Student).Count);

        var result = BookWith(CreateService(db, rooms, sender), RoomId, Teacher, Start, 2);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(rooms.Conflicts, Is.EqualTo(1));
        Assert.That(sender.CountsAtDelivery, Is.EqualTo(new[] { 2, 2 }));
        var notices = ReadNotifications(Student);
        Assert.That(notices.Select(notice => notice.BookingId), Is.EquivalentTo(result.Displaced.Select(booking => booking.Id)));
        Assert.That(notices.Select(notice => notice.Id).Distinct(), Has.Exactly(2).Items);
        var notice = notices.Single(item => item.BookingId == original.Id);
        Assert.That(notice.RecipientId, Is.EqualTo(Student));
        Assert.That(notice.RoomId, Is.EqualTo(RoomId));
        Assert.That(notice.RoomName, Is.EqualTo("Р-301"));
        Assert.That(notice.Reason, Is.EqualTo("DisplacedByHigherPriority"));
        Assert.That(notice.StartUtc.Ticks, Is.EqualTo(Start.Ticks));
        Assert.That(notice.EndUtc.Ticks, Is.EqualTo(Start.AddHours(1).Ticks));
        Assert.That(notice.CreatedUtc.Ticks, Is.EqualTo(new FixedClock().UtcNow.Ticks));
        Assert.That(new[] { notice.StartUtc.Kind, notice.EndUtc.Kind, notice.CreatedUtc.Kind }, Is.All.EqualTo(DateTimeKind.Utc));
        Assert.That(ReadNotifications(Teacher), Is.Empty);
        Assert.That(ReadRoom().Bookings.Select(booking => booking.Owner.Id), Is.All.EqualTo(Teacher));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void ConcurrentCancelAndReschedule_UseLatestState(bool cancelFirst)
    {
        using var db = new RoomBookingDbContext(_options);
        using var other = new RoomBookingDbContext(_options);
        var rival = CreateService(other);
        var id = BookWith(rival, RoomId, Student, Start, 1).Created.Single().Id;
        var movedStart = Start.AddHours(2);
        var rooms = new InterleavedRepository(db, () =>
        {
            if (cancelFirst)
                Assert.That(rival.Cancel(RoomId, id, Student).IsSuccess, Is.True);
            else
                Assert.That(rival.Reschedule(RoomId, id, Student, movedStart, movedStart.AddHours(1)).Created.Single().Id, Is.EqualTo(id));
        });
        var service = CreateService(db, rooms);

        if (cancelFirst)
            Assert.That(service.Reschedule(RoomId, id, Student, movedStart, movedStart.AddHours(1)).Error?.Code,
                Is.EqualTo(BookingErrorCode.BookingNotFound));
        else
            Assert.That(service.Cancel(RoomId, id, Student).IsSuccess, Is.True);

        Assert.That(rooms.Conflicts, Is.EqualTo(1));
        Assert.That(ReadRoom().Bookings, Is.Empty);
        Assert.That(ReadNotifications(Student), Is.Empty);
    }

    [Test]
    public void FailedNotificationInsert_RollsBackSeriesAndKeepsDisplacedBookings()
    {
        using var db = new RoomBookingDbContext(_options);
        var sender = new RecordingSender(() => ReadNotifications(Student).Count);
        var service = CreateService(db, sender: sender);
        var ids = BookWith(service, RoomId, Student, Start, 2).Created.Select(booking => booking.Id).ToArray();
        db.Database.ExecuteSqlRaw("""
            CREATE TRIGGER RejectSecondNotification BEFORE INSERT ON Notifications
            WHEN (SELECT COUNT(*) FROM Notifications) = 1
            BEGIN SELECT RAISE(ABORT, 'notification insert failed'); END;
            """);

        Assert.That(() => BookWith(service, RoomId, Teacher, Start, 2),
            Throws.TypeOf<DbUpdateException>().With.InnerException.Message.Contains("notification insert failed"));
        Assert.That(ReadRoom().Bookings.Select(booking => booking.Id), Is.EquivalentTo(ids));
        Assert.That(ReadNotifications(Student), Is.Empty);
        Assert.That(sender.CountsAtDelivery, Is.Empty);

        db.Database.ExecuteSqlRaw("DROP TRIGGER RejectSecondNotification");
        Assert.That(BookWith(service, RoomId, Teacher, Start, 2).IsSuccess, Is.True);
        Assert.That(ReadNotifications(Student), Has.Count.EqualTo(2));
    }

    [Test]
    public void Mvp02File_AddsNotificationTableWithoutLosingExistingBookings()
    {
        Guid id;
        using (var db = new RoomBookingDbContext(_options))
        {
            id = BookWith(CreateService(db), RoomId, Student, Start, 1).Created.Single().Id;
            db.Database.ExecuteSqlRaw("DROP TABLE Notifications");
        }

        using var reopened = new RoomBookingDbContext(_options);
        reopened.InitializeUtcStorage();
        reopened.InitializeUtcStorage();
        Assert.That(ReadRoom().Bookings.Single().Id, Is.EqualTo(id));
        Assert.That(BookWith(CreateService(reopened), RoomId, Teacher, Start, 1).IsSuccess, Is.True);
        Assert.That(ReadNotifications(Student).Single().BookingId, Is.EqualTo(id));
    }

    [Test]
    public void TemporaryWriteLock_ReloadsAfterProviderTimesOut()
    {
        using var db = new RoomBookingDbContext(_options);
        using var locker = new SqliteConnection(_connectionString);
        locker.Open();
        using var transaction = locker.BeginTransaction();
        var rooms = new InterleavedRepository(db, () => { }, onConflict: () => transaction.Rollback());

        var result = BookWith(CreateService(db, rooms), RoomId, Student, Start, 1);

        Assert.That(rooms.Conflicts, Is.EqualTo(1));
        Assert.That(rooms.Reads, Is.EqualTo(2));
        Assert.That(result.IsSuccess, Is.True);
        Assert.That(ReadRoom().Bookings.Single().Id, Is.EqualTo(result.Created.Single().Id));
    }

    private Func<BookingService, BookingResult> Book(Guid roomId, Guid user, DateTime start, int weeks) =>
        service => BookWith(service, roomId, user, start, weeks);

    private static BookingResult BookWith(BookingService service, Guid roomId, Guid user, DateTime start, int weeks) =>
        service.BookWeekly(roomId, user, start, start.AddHours(1), weeks);

    private Task<BookingResult> Run(Func<BookingService, BookingResult> operation, Barrier barrier) =>
        Task.Factory.StartNew(() =>
        {
            using var db = new RoomBookingDbContext(_options);
            var rooms = new InterleavedRepository(db, () =>
            {
                if (!barrier.SignalAndWait(TimeSpan.FromSeconds(10)))
                    throw new TimeoutException("Both operations must load a snapshot before either saves");
            });
            return operation(CreateService(db, rooms));
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    private static BookingService CreateService(RoomBookingDbContext db, IRoomRepository? rooms = null, INotificationSender? sender = null) =>
        new(rooms ?? new SqliteRoomRepository(db), new SqliteUserRepository(db), new FixedClock(), sender,
            BookingPolicy.CreateDefault(Calendar), Calendar);

    private Room ReadRoom()
    {
        using var db = new RoomBookingDbContext(_options);
        return new SqliteRoomRepository(db).FindById(RoomId)!;
    }

    private IReadOnlyList<DisplacementNotification> ReadNotifications(Guid user)
    {
        var services = new ServiceCollection();
        services.AddRoomBooking(_connectionString);
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        return scope.ServiceProvider.GetRequiredService<INotificationReader>().GetForUser(user);
    }

    private sealed class FixedClock : IClock
    {
        public DateTime UtcNow => Start.AddDays(-1);
    }

    private sealed class RecordingSender(Func<int> persistedCount) : INotificationSender
    {
        public List<int> CountsAtDelivery { get; } = new();
        public void NotifyDisplaced(Booking displacedBooking) => CountsAtDelivery.Add(persistedCount());
    }

    private sealed class InterleavedRepository(RoomBookingDbContext db, Action afterFirstRead, Action? onConflict = null) : IRoomRepository
    {
        private readonly SqliteRoomRepository _rooms = new(db);
        public int Conflicts { get; private set; }
        public int Reads { get; private set; }

        public Room? FindById(Guid roomId)
        {
            var room = _rooms.FindById(roomId);
            if (++Reads == 1)
                afterFirstRead();

            return room;
        }

        public IReadOnlyList<Room> GetAll() => _rooms.GetAll();
        public IReadOnlyList<ActiveBooking> GetActiveBookings(Guid userId, DateTime utcNow) => _rooms.GetActiveBookings(userId, utcNow);

        public void Save(Room room) => _rooms.Save(room);

        public void Save(Room room, IReadOnlyList<DisplacementNotification> notifications)
        {
            try
            {
                _rooms.Save(room, notifications);
            }
            catch (BookingWriteConflictException)
            {
                Conflicts++;
                onConflict?.Invoke();
                throw;
            }
        }
    }
}
