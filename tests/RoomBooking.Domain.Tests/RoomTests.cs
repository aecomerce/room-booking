using RoomBooking.Domain.Results;
using RoomBooking.Domain.Rooms;
using RoomBooking.Domain.Scheduling;
using RoomBooking.Domain.Users;

namespace RoomBooking.Domain.Tests;

[TestFixture]
public class RoomTests
{
    [Test]
    public void Book_AddsBooking_WhenSlotIsFree()
    {
        var room = TestData.Room();
        var student = TestData.Student();

        var result = Book(room, student, TestData.Wednesday(10, 12));

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(room.Bookings.Count, Is.EqualTo(1));
        Assert.That(room.Bookings[0].IsOwnedBy(student), Is.True);
    }

    [Test]
    public void Book_IsRejected_WhenSlotOverlapsBookingOfSamePriority()
    {
        var room = TestData.Room();
        Book(room, TestData.Student(), TestData.Wednesday(10, 12));

        var result = Book(room, TestData.Student(), TestData.Wednesday(11, 13));

        Assert.That(result.Error?.Code, Is.EqualTo(BookingErrorCode.Overlap));
        Assert.That(room.Bookings.Count, Is.EqualTo(1));
    }

    [Test]
    public void Book_Succeeds_WhenSlotIsAdjacentToExisting()
    {
        var room = TestData.Room();
        Book(room, TestData.Student(), TestData.Wednesday(10, 12));

        var result = Book(room, TestData.Student(), TestData.Wednesday(12, 14));

        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public void Book_ByTeacher_DisplacesStudentBooking()
    {
        var room = TestData.Room();
        var studentBooking = Book(room, TestData.Student(), TestData.Wednesday(10, 12)).Created[0];

        var result = Book(room, TestData.Teacher(), TestData.Wednesday(11, 13));

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Displaced.Count, Is.EqualTo(1));
        Assert.That(result.Displaced[0], Is.EqualTo(studentBooking));
        Assert.That(room.Bookings.Contains(studentBooking), Is.False);
    }

    [Test]
    public void Book_ByStudent_DoesNotDisplaceTeacherBooking()
    {
        var room = TestData.Room();
        Book(room, TestData.Teacher(), TestData.Wednesday(10, 12));

        var result = Book(room, TestData.Student(), TestData.Wednesday(11, 13));

        Assert.That(result.Error?.Code, Is.EqualTo(BookingErrorCode.Overlap));
    }

    [Test]
    public void Book_ByTeacher_DoesNotDisplaceAnotherTeacher()
    {
        var room = TestData.Room();
        Book(room, TestData.Teacher(), TestData.Wednesday(10, 12));

        var result = Book(room, TestData.Teacher(), TestData.Wednesday(11, 13));

        Assert.That(result.Error?.Code, Is.EqualTo(BookingErrorCode.Overlap));
    }

    [Test]
    public void Book_IsRejected_WhenPolicyIsViolated()
    {
        var room = TestData.Room();

        var result = Book(room, TestData.Student(), TestData.Wednesday(9, 14));

        Assert.That(result.Error?.Code, Is.EqualTo(BookingErrorCode.TooLong));
        Assert.That(room.Bookings.Count, Is.EqualTo(0));
    }

    [Test]
    public void BookSeries_BooksAllSlots_WhenAllAreFree()
    {
        var room = TestData.Room();
        var slots = Recurrence.Weekly(TestData.Wednesday(10, 12), occurrences: 4);

        var result = BookSeries(room, TestData.Teacher(), slots);

        Assert.That(result.Created.Count, Is.EqualTo(4));
        Assert.That(room.Bookings.Count, Is.EqualTo(4));
    }

    [Test]
    public void BookSeries_BooksNothing_WhenOneSlotIsOccupied()
    {
        var room = TestData.Room();
        var thirdWeek = TestData.Wednesday(10, 12).ShiftBy(TimeSpan.FromDays(14));
        Book(room, TestData.Teacher(), thirdWeek);
        var slots = Recurrence.Weekly(TestData.Wednesday(10, 12), occurrences: 4);

        var result = BookSeries(room, TestData.Teacher(), slots);

        Assert.That(result.Error?.Code, Is.EqualTo(BookingErrorCode.Overlap));
        Assert.That(room.Bookings.Count, Is.EqualTo(1));
    }

    [Test]
    public void BookSeries_IsRejected_WhenSlotsOverlapEachOther()
    {
        var room = TestData.Room();
        var slots = new[] { TestData.Wednesday(10, 12), TestData.Wednesday(11, 13) };

        var result = BookSeries(room, TestData.Teacher(), slots);

        Assert.That(result.Error?.Code, Is.EqualTo(BookingErrorCode.Overlap));
        Assert.That(room.Bookings.Count, Is.EqualTo(0));
    }

    [Test]
    public void Cancel_RemovesBooking_WhenCalledByOwner()
    {
        var room = TestData.Room();
        var student = TestData.Student();
        var booking = Book(room, student, TestData.Wednesday(10, 12)).Created[0];

        var result = room.Cancel(booking.Id, student);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(room.Bookings.Count, Is.EqualTo(0));
    }

    [Test]
    public void Cancel_IsRejected_WhenCalledByAnotherUser()
    {
        var room = TestData.Room();
        var booking = Book(room, TestData.Student(), TestData.Wednesday(10, 12)).Created[0];

        var result = room.Cancel(booking.Id, TestData.Student("Другой"));

        Assert.That(result.Error?.Code, Is.EqualTo(BookingErrorCode.NotOwner));
        Assert.That(room.Bookings.Count, Is.EqualTo(1));
    }

    [Test]
    public void Cancel_ReturnsNotFound_ForUnknownBooking()
    {
        var result = TestData.Room().Cancel(Guid.NewGuid(), TestData.Student());

        Assert.That(result.Error?.Code, Is.EqualTo(BookingErrorCode.BookingNotFound));
    }

    [Test]
    public void Reschedule_KeepsBookingIdentity()
    {
        var room = TestData.Room();
        var student = TestData.Student();
        var booking = Book(room, student, TestData.Wednesday(10, 12)).Created[0];

        var result = Reschedule(room, booking.Id, student, TestData.Wednesday(14, 16));

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(room.Bookings[0].Id, Is.EqualTo(booking.Id));
        Assert.That(room.Bookings[0].Slot, Is.EqualTo(TestData.Wednesday(14, 16)));
    }

    [Test]
    public void Reschedule_DoesNotConflictWithItself()
    {
        var room = TestData.Room();
        var student = TestData.Student();
        var booking = Book(room, student, TestData.Wednesday(10, 12)).Created[0];

        var result = Reschedule(room, booking.Id, student, TestData.Wednesday(11, 13));

        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public void Reschedule_LeavesBookingUnchanged_WhenNewSlotIsOccupied()
    {
        var room = TestData.Room();
        var student = TestData.Student();
        var booking = Book(room, student, TestData.Wednesday(10, 12)).Created[0];
        Book(room, TestData.Teacher(), TestData.Wednesday(14, 16));

        var result = Reschedule(room, booking.Id, student, TestData.Wednesday(15, 17));

        Assert.That(result.Error?.Code, Is.EqualTo(BookingErrorCode.Overlap));
        Assert.That(booking.Slot, Is.EqualTo(TestData.Wednesday(10, 12)));
    }

    [Test]
    public void GetBookingsOn_ReturnsOnlyThatDay_OrderedByStart()
    {
        var room = TestData.Room();
        Book(room, TestData.Teacher(), TestData.Wednesday(14, 16));
        Book(room, TestData.Teacher(), TestData.Wednesday(10, 12));
        Book(room, TestData.Teacher(), TestData.Wednesday(10, 12).ShiftBy(TimeSpan.FromDays(1)));

        var bookings = room.GetBookingsOn(new DateOnly(2026, 12, 2));

        Assert.That(bookings.Count, Is.EqualTo(2));
        Assert.That(bookings[0].Slot, Is.EqualTo(TestData.Wednesday(10, 12)));
    }

    [Test]
    public void Constructor_Throws_WhenBookingBelongsToAnotherRoom()
    {
        var anotherRoomId = Guid.NewGuid();
        var foreignBooking = new Booking(
            Guid.NewGuid(), anotherRoomId, TestData.Student(), TestData.Wednesday(10, 12));

        Assert.Throws<ArgumentException>(
            () => _ = new Room(Guid.NewGuid(), "Р-401", 30, new[] { foreignBooking }));
    }

    private static BookingResult Book(Room room, User user, TimeSlot slot) =>
        room.Book(user, slot, TestData.Policy, TestData.Now);

    private static BookingResult BookSeries(
        Room room, User user, IReadOnlyCollection<TimeSlot> slots) =>
        room.BookSeries(user, slots, TestData.Policy, TestData.Now);

    private static BookingResult Reschedule(Room room, Guid bookingId, User user, TimeSlot slot) =>
        room.Reschedule(bookingId, user, slot, TestData.Policy, TestData.Now);
}
