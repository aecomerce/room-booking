using RoomBooking.Application.Abstractions;
using RoomBooking.Application.Bookings;
using RoomBooking.Application.Notifications;
using RoomBooking.Domain.Results;
using RoomBooking.Domain.Rooms;
using RoomBooking.Domain.Rules;
using RoomBooking.Domain.Scheduling;
using RoomBooking.Domain.Users;

namespace RoomBooking.Application.Tests;

[TestFixture]
public sealed class BookingRetryTests
{
    private static readonly DateTime Start = new(2026, 12, 2, 5, 0, 0, DateTimeKind.Utc);
    private static readonly UniversityCalendar Calendar = new(TimeZoneInfo.FindSystemTimeZoneById("Asia/Yekaterinburg"));
    private static readonly User Student = new(Guid.NewGuid(), "Student", UserRole.Student);
    private static readonly User Teacher = new(Guid.NewGuid(), "Teacher", UserRole.Teacher);

    [Test]
    public void Book_ReloadsAndReturnsOverlapWhenAnotherBookingWins()
    {
        var rooms = new ConflictingRepository { ConflictsRemaining = 1 };
        rooms.AfterConflict = () => rooms.Current = new Room(rooms.Current.Id, "Room", 20,
            [new Booking(Guid.NewGuid(), rooms.Current.Id, Student, new TimeSlot(Start, Start.AddHours(1)))]);
        var result = CreateService(rooms, new()).Book(rooms.Current.Id, Student.Id, Start, Start.AddHours(1));

        Assert.That(result.Error?.Code, Is.EqualTo(BookingErrorCode.Overlap));
        Assert.That(rooms.Reads, Is.EqualTo(2));
        Assert.That(rooms.Writes, Is.EqualTo(1));
    }

    [Test]
    public void Book_ReportsBusyAfterFourAttemptsWithoutPublishingDisplacements()
    {
        var rooms = new ConflictingRepository { ConflictsRemaining = 4 };
        rooms.Current = new Room(rooms.Current.Id, "Room", 20,
            [new Booking(Guid.NewGuid(), rooms.Current.Id, Student, new TimeSlot(Start, Start.AddHours(1)))]);
        var sender = new RecordingNotificationSender();
        var result = CreateService(rooms, sender).Book(rooms.Current.Id, Teacher.Id, Start, Start.AddHours(1));

        Assert.That(result.Error?.Code, Is.EqualTo(BookingErrorCode.BookingStorageBusy));
        Assert.That(rooms.Reads, Is.EqualTo(4));
        Assert.That(rooms.Writes, Is.EqualTo(4));
        Assert.That(rooms.Current.Bookings.Single().Owner, Is.EqualTo(Student));
        Assert.That(sender.Notified, Is.Empty);
    }

    private static BookingService CreateService(ConflictingRepository rooms, RecordingNotificationSender sender)
    {
        var users = new InMemoryUserRepository();
        users.Add(Student);
        users.Add(Teacher);
        return new BookingService(rooms, users, new FixedClock(Start.AddDays(-1)), sender,
            BookingPolicy.CreateDefault(Calendar), Calendar);
    }

    private sealed class ConflictingRepository : IRoomRepository
    {
        public Room Current { get; set; } = new(Guid.NewGuid(), "Room", 20);
        public int Reads { get; private set; }
        public int Writes { get; private set; }
        public int ConflictsRemaining { get; set; }
        public Action? AfterConflict { get; set; }

        public Room? FindById(Guid roomId)
        {
            Reads++;
            return new Room(Current.Id, Current.Name, Current.Capacity, Current.Bookings);
        }

        public IReadOnlyList<Room> GetAll() => [Current];
        public IReadOnlyList<ActiveBooking> GetActiveBookings(Guid userId, DateTime utcNow) => throw new NotSupportedException();

        public void Save(Room room) => Current = room;

        public void Save(Room room, IReadOnlyList<DisplacementNotification> notifications)
        {
            Writes++;
            if (ConflictsRemaining-- > 0)
            {
                AfterConflict?.Invoke();
                throw new BookingWriteConflictException(new InvalidOperationException("Version changed"));
            }

            Save(room);
        }
    }
}
