using RoomBooking.Domain.Scheduling;
using RoomBooking.Application.Bookings;
using RoomBooking.Domain.Results;
using RoomBooking.Domain.Rooms;
using RoomBooking.Domain.Rules;
using RoomBooking.Domain.Users;

namespace RoomBooking.Application.Tests;

[TestFixture]
public class BookingServiceTests
{
    // Вторник, 1 декабря 2026, 09:00
    private static readonly UniversityCalendar Calendar = new(TimeZoneInfo.FindSystemTimeZoneById("Asia/Yekaterinburg"));
    private static readonly DateTime Now = new(2026, 12, 1, 4, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime WednesdayTen = new(2026, 12, 2, 5, 0, 0, DateTimeKind.Utc);

    private InMemoryRoomRepository _rooms = null!;
    private InMemoryUserRepository _users = null!;
    private RecordingNotificationSender _notifications = null!;
    private BookingService _service = null!;
    private Room _room = null!;
    private User _student = null!;
    private User _teacher = null!;

    [SetUp]
    public void SetUp()
    {
        _rooms = new InMemoryRoomRepository();
        _users = new InMemoryUserRepository();
        _notifications = new RecordingNotificationSender();
        _service = new BookingService(
            _rooms, _users, new FixedClock(Now), _notifications, BookingPolicy.CreateDefault(Calendar), Calendar);

        _room = new Room(Guid.NewGuid(), "Р-401", 30);
        _student = new User(Guid.NewGuid(), "Студент", UserRole.Student);
        _teacher = new User(Guid.NewGuid(), "Преподаватель", UserRole.Teacher);
        _rooms.Add(_room);
        _users.Add(_student);
        _users.Add(_teacher);
    }

    [Test]
    public void Book_SavesRoom_WhenBookingSucceeds()
    {
        var result = _service.Book(_room.Id, _student.Id, WednesdayTen, WednesdayTen.AddHours(2));

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(_rooms.SaveCount, Is.EqualTo(1));
    }

    [Test]
    public void Book_DoesNotSave_WhenBookingFails()
    {
        var result = _service.Book(_room.Id, _student.Id, WednesdayTen, WednesdayTen.AddHours(5));

        Assert.That(result.Error?.Code, Is.EqualTo(BookingErrorCode.TooLong));
        Assert.That(_rooms.SaveCount, Is.EqualTo(0));
    }

    [Test]
    public void Book_ReturnsInvalidTimeRange_WhenEndIsBeforeStart()
    {
        var result = _service.Book(_room.Id, _student.Id, WednesdayTen, WednesdayTen.AddHours(-1));

        Assert.That(result.Error?.Code, Is.EqualTo(BookingErrorCode.InvalidTimeRange));
    }

    [Test]
    public void Book_ReturnsRoomNotFound_ForUnknownRoom()
    {
        var unknownRoomId = Guid.NewGuid();

        var result = _service.Book(
            unknownRoomId, _student.Id, WednesdayTen, WednesdayTen.AddHours(1));

        Assert.That(result.Error?.Code, Is.EqualTo(BookingErrorCode.RoomNotFound));
    }

    [Test]
    public void Book_ReturnsUserNotFound_ForUnknownUser()
    {
        var unknownUserId = Guid.NewGuid();

        var result = _service.Book(_room.Id, unknownUserId, WednesdayTen, WednesdayTen.AddHours(1));

        Assert.That(result.Error?.Code, Is.EqualTo(BookingErrorCode.UserNotFound));
    }

    [Test]
    public void Book_NotifiesOwner_WhenBookingIsDisplaced()
    {
        _service.Book(_room.Id, _student.Id, WednesdayTen, WednesdayTen.AddHours(2));

        _service.Book(_room.Id, _teacher.Id, WednesdayTen, WednesdayTen.AddHours(1));

        Assert.That(_notifications.Notified.Count, Is.EqualTo(1));
        Assert.That(_notifications.Notified[0].IsOwnedBy(_student), Is.True);
    }

    [Test]
    public void BookWeekly_CreatesBookingForEachWeek()
    {
        var result = _service.BookWeekly(
            _room.Id, _teacher.Id, WednesdayTen, WednesdayTen.AddHours(2), weeks: 3);

        Assert.That(result.Created.Count, Is.EqualTo(3));
    }

    [TestCase(1, 1)]
    [TestCase(52, 52)]
    [TestCase(0, 0)]
    [TestCase(-1, 0)]
    [TestCase(53, 0)]
    [TestCase(int.MaxValue, 0)]
    public void BookWeekly_EnforcesCommonLengthBeforeWriting(int weeks, int expectedCount)
    {
        var result = _service.BookWeekly(_room.Id, _teacher.Id, WednesdayTen, WednesdayTen.AddHours(1), weeks);

        Assert.That(result.Error?.Code, Is.EqualTo(expectedCount > 0 ? null : BookingErrorCode.InvalidWeeks));
        Assert.That(_room.Bookings, Has.Count.EqualTo(expectedCount));
        Assert.That(_rooms.SaveCount, Is.EqualTo(expectedCount > 0 ? 1 : 0));
    }

    [Test]
    public void BookWeekly_RejectsUnrepresentableFutureOccurrenceWithoutWriting()
    {
        var start = new DateTime(9999, 12, 29, 5, 0, 0, DateTimeKind.Utc);
        var result = _service.BookWeekly(_room.Id, _teacher.Id, start, start.AddHours(1), 2);

        Assert.That(result.Error?.Code, Is.EqualTo(BookingErrorCode.InvalidWeeks));
        Assert.That(_room.Bookings, Is.Empty);
        Assert.That(_rooms.SaveCount, Is.Zero);
    }

    [Test]
    public void Cancel_SavesRoom_WhenCancelledByOwner()
    {
        var booking = _service
            .Book(_room.Id, _student.Id, WednesdayTen, WednesdayTen.AddHours(2))
            .Created[0];

        var result = _service.Cancel(_room.Id, booking.Id, _student.Id);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(_rooms.SaveCount, Is.EqualTo(2));
    }

    [Test]
    public void Reschedule_MovesBooking()
    {
        var booking = _service
            .Book(_room.Id, _student.Id, WednesdayTen, WednesdayTen.AddHours(2))
            .Created[0];
        var newStart = WednesdayTen.AddHours(4);

        var result = _service.Reschedule(
            _room.Id, booking.Id, _student.Id, newStart, newStart.AddHours(1));

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(booking.Slot.Start, Is.EqualTo(newStart));
    }
}
