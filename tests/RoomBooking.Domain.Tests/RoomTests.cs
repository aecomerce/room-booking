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
        Assert.That(Recurrence.TryWeekly(TestData.Wednesday(10, 12), 4, TestData.Calendar, out var slots), Is.Null);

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
        Assert.That(Recurrence.TryWeekly(TestData.Wednesday(10, 12), 4, TestData.Calendar, out var slots), Is.Null);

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
    public void GetBookingsIn_ReturnsOnlyThatDay_OrderedByStart()
    {
        var room = TestData.Room();
        Book(room, TestData.Teacher(), TestData.Wednesday(14, 16));
        Book(room, TestData.Teacher(), TestData.Wednesday(10, 12));
        Book(room, TestData.Teacher(), TestData.Wednesday(10, 12).ShiftBy(TimeSpan.FromDays(1)));

        var bookings = room.GetBookingsIn(TestData.Calendar.GetDayPeriod(new DateOnly(2026, 12, 2))!);

        Assert.That(bookings.Count, Is.EqualTo(2));
        Assert.That(bookings[0].Slot, Is.EqualTo(TestData.Wednesday(10, 12)));
    }

    [Test]
    public void Book_IsRejected_WhenOutsideWorkingHours()
    {
        var room = TestData.Room();

        var result = Book(room, TestData.Student(), TestData.Wednesday(7, 8));

        Assert.That(result.Error?.Code, Is.EqualTo(BookingErrorCode.OutsideWorkingHours));
        Assert.That(room.Bookings, Is.Empty);
    }

    [Test]
    public void BookSeries_BooksNothing_WhenOneSlotIsOutsideWorkingHours()
    {
        var room = TestData.Room();
        var teacher = TestData.Teacher();
        var existing = Book(room, TestData.Student(), TestData.Wednesday(10, 12)).Created[0];
        var slots = new[]
        {
            existing.Slot,
            TestData.Wednesday(21, 23).ShiftBy(TimeSpan.FromDays(7))
        };

        var result = BookSeries(room, teacher, slots);

        Assert.That(result.Error?.Code, Is.EqualTo(BookingErrorCode.OutsideWorkingHours));
        Assert.That(result.Created, Is.Empty);
        Assert.That(result.Displaced, Is.Empty);
        Assert.That(room.Bookings, Is.EqualTo(new[] { existing }));
    }

    [Test]
    public void Reschedule_LeavesBookingUnchanged_WhenNewSlotIsOutsideWorkingHours()
    {
        var room = TestData.Room();
        var teacher = TestData.Teacher();
        var originalSlot = TestData.Wednesday(10, 12);
        var booking = Book(room, teacher, originalSlot).Created[0];

        var result = Reschedule(room, booking.Id, teacher, TestData.Wednesday(21, 23));

        Assert.That(result.Error?.Code, Is.EqualTo(BookingErrorCode.OutsideWorkingHours));
        Assert.That(room.Bookings, Is.EqualTo(new[] { booking }));
        Assert.That(booking.Slot, Is.EqualTo(originalSlot));
    }

    [Test]
    public void GetFreeSlots_ReturnsWholePeriod_WhenRoomHasNoBookings()
    {
        var room = TestData.Room();
        var period = new TimeSlot(TestData.Local(2026, 11, 28, 6),
            TestData.Local(2026, 11, 29, 23));

        var freeSlots = room.GetFreeSlots(period);

        Assert.That(freeSlots, Is.EqualTo(new[] { period }));
    }

    [Test]
    public void GetFreeSlots_ReturnsMaximalGapsInOrder_WithoutChangingBookings()
    {
        var room = TestData.Room();
        var teacher = TestData.Teacher();
        var later = Book(room, teacher, TestData.Wednesday(14, 16)).Created[0];
        var earlier = Book(room, teacher, TestData.Wednesday(10, 12)).Created[0];

        var freeSlots = room.GetFreeSlots(TestData.Wednesday(9, 18));

        Assert.That(freeSlots, Is.EqualTo(new[]
        {
            TestData.Wednesday(9, 10),
            TestData.Wednesday(12, 14),
            TestData.Wednesday(16, 18)
        }));
        Assert.That(room.Bookings, Is.EqualTo(new[] { later, earlier }));
        Assert.That(later.Slot, Is.EqualTo(TestData.Wednesday(14, 16)));
        Assert.That(earlier.Slot, Is.EqualTo(TestData.Wednesday(10, 12)));
    }

    [Test]
    public void GetFreeSlots_ReturnsEmpty_WhenOneBookingCoversWholePeriod()
    {
        var room = TestData.Room();
        Book(room, TestData.Teacher(), TestData.Wednesday(10, 13));

        var freeSlots = room.GetFreeSlots(TestData.Wednesday(11, 12));

        Assert.That(freeSlots, Is.Empty);
    }

    [Test]
    public void GetFreeSlots_ReturnsEmpty_WhenAdjacentBookingsCoverWholePeriod()
    {
        var room = TestData.Room();
        var teacher = TestData.Teacher();
        Book(room, teacher, TestData.Wednesday(10, 12));
        Book(room, teacher, TestData.Wednesday(12, 14));

        var freeSlots = room.GetFreeSlots(TestData.Wednesday(10, 14));

        Assert.That(freeSlots, Is.Empty);
    }

    [Test]
    public void GetFreeSlots_ClipsBookingsCrossingPeriodBoundaries()
    {
        var roomId = Guid.NewGuid();
        var teacher = TestData.Teacher();
        var midnight = TestData.Local(2026, 12, 2);
        var room = new Room(roomId, "Р-401", 30, new[]
        {
            new Booking(Guid.NewGuid(), roomId, teacher,
                new TimeSlot(midnight.AddHours(-1), midnight.AddHours(1))),
            new Booking(Guid.NewGuid(), roomId, teacher, TestData.Wednesday(3, 5))
        });

        var freeSlots = room.GetFreeSlots(TestData.Wednesday(0, 4));

        Assert.That(freeSlots, Is.EqualTo(new[] { TestData.Wednesday(1, 3) }));
    }

    [Test]
    public void GetFreeSlots_IgnoresBookingsTouchingPeriodBoundaries()
    {
        var room = TestData.Room();
        var teacher = TestData.Teacher();
        Book(room, teacher, TestData.Wednesday(8, 10));
        Book(room, teacher, TestData.Wednesday(12, 14));
        var period = TestData.Wednesday(10, 12);

        var freeSlots = room.GetFreeSlots(period);

        Assert.That(freeSlots, Is.EqualTo(new[] { period }));
    }

    [Test]
    public void GetFreeSlots_IncludesOneTickGap()
    {
        var room = TestData.Room();
        var teacher = TestData.Teacher();
        var period = TestData.Wednesday(10, 12);
        var gapStart = period.Start.AddHours(1);
        var gapEnd = gapStart.AddTicks(1);
        Book(room, teacher, new TimeSlot(period.Start, gapStart));
        Book(room, teacher, new TimeSlot(gapEnd, period.End));

        var freeSlots = room.GetFreeSlots(period);

        Assert.That(freeSlots, Is.EqualTo(new[] { new TimeSlot(gapStart, gapEnd) }));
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
