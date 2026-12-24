using RoomBooking.Domain.Results;
using RoomBooking.Domain.Rules;
using RoomBooking.Domain.Scheduling;
using RoomBooking.Domain.Users;

namespace RoomBooking.Domain.Tests;

[TestFixture]
public class BookingRulesTests
{
    private static readonly DateTime Saturday = TestData.Local(2026, 12, 5, 10);

    [Test]
    public void NotInPast_RejectsSlotThatAlreadyStarted()
    {
        var slot = new TimeSlot(TestData.Now.AddHours(-1), TestData.Now.AddHours(1));
        var request = new BookingRequest(TestData.Student(), slot);

        var error = new NotInPastRule().Check(request, TestData.Now);

        Assert.That(error?.Code, Is.EqualTo(BookingErrorCode.InPast));
    }

    [Test]
    public void MaxDuration_AllowsExactlyMaximum()
    {
        var request = new BookingRequest(TestData.Student(), TestData.Wednesday(10, 13));

        var error = new MaxDurationRule(TimeSpan.FromHours(3)).Check(request, TestData.Now);

        Assert.That(error, Is.Null);
    }

    [Test]
    public void MaxDuration_RejectsLongerSlot()
    {
        var request = new BookingRequest(TestData.Student(), TestData.Wednesday(10, 14));

        var error = new MaxDurationRule(TimeSpan.FromHours(3)).Check(request, TestData.Now);

        Assert.That(error?.Code, Is.EqualTo(BookingErrorCode.TooLong));
    }

    [Test]
    public void StudentWeekdaysOnly_RejectsStudentOnSaturday()
    {
        var slot = new TimeSlot(Saturday, Saturday.AddHours(2));
        var request = new BookingRequest(TestData.Student(), slot);

        var error = new StudentWeekdaysOnlyRule(TestData.Calendar).Check(request, TestData.Now);

        Assert.That(error?.Code, Is.EqualTo(BookingErrorCode.WeekendNotAllowed));
    }

    [Test]
    public void StudentWeekdaysOnly_AllowsTeacherOnSaturday()
    {
        var slot = new TimeSlot(Saturday, Saturday.AddHours(2));
        var request = new BookingRequest(TestData.Teacher(), slot);

        var error = new StudentWeekdaysOnlyRule(TestData.Calendar).Check(request, TestData.Now);

        Assert.That(error, Is.Null);
    }

    [Test]
    public void StudentWeekdaysOnly_RejectsSlotCrossingIntoSaturday()
    {
        var fridayEvening = TestData.Local(2026, 12, 4, 23);
        var slot = new TimeSlot(fridayEvening, fridayEvening.AddHours(2));
        var request = new BookingRequest(TestData.Student(), slot);

        var error = new StudentWeekdaysOnlyRule(TestData.Calendar).Check(request, TestData.Now);

        Assert.That(error?.Code, Is.EqualTo(BookingErrorCode.WeekendNotAllowed));
    }

    [Test]
    public void StudentWeekdaysOnly_AllowsSlotEndingExactlyAtMidnight()
    {
        var fridayEvening = TestData.Local(2026, 12, 4, 22);
        var slot = new TimeSlot(fridayEvening, fridayEvening.AddHours(2));
        var request = new BookingRequest(TestData.Student(), slot);

        var error = new StudentWeekdaysOnlyRule(TestData.Calendar).Check(request, TestData.Now);

        Assert.That(error, Is.Null);
    }

    [TestCase(10, 12)]
    [TestCase(8, 10)]
    [TestCase(20, 22)]
    public void WorkingHours_AllowsSlotsWithinWorkingHours(int startHour, int endHour)
    {
        var request = new BookingRequest(TestData.Student(), TestData.Wednesday(startHour, endHour));

        var error = new WorkingHoursRule(TestData.Calendar).Check(request, TestData.Now);

        Assert.That(error, Is.Null);
    }

    [TestCase(7, 9)]
    [TestCase(21, 23)]
    [TestCase(6, 7)]
    [TestCase(22, 23)]
    [TestCase(23, 24)]
    [TestCase(22, 25)]
    [TestCase(8, 58)]
    public void WorkingHours_RejectsSlotsOutsideWorkingHours(int startHour, int endHour)
    {
        var request = new BookingRequest(TestData.Teacher(), TestData.Wednesday(startHour, endHour));

        var error = new WorkingHoursRule(TestData.Calendar).Check(request, TestData.Now);

        Assert.That(error?.Code, Is.EqualTo(BookingErrorCode.OutsideWorkingHours));
    }

    [TestCase(-1, 0)]
    [TestCase(0, 1)]
    public void WorkingHours_RejectsSlotsOneTickOutsideWorkingHours(int startOffset, int endOffset)
    {
        var workingDay = TestData.Wednesday(8, 22);
        var slot = new TimeSlot(workingDay.Start.AddTicks(startOffset), workingDay.End.AddTicks(endOffset));
        var request = new BookingRequest(TestData.Student(), slot);

        var error = new WorkingHoursRule(TestData.Calendar).Check(request, TestData.Now);

        Assert.That(error?.Code, Is.EqualTo(BookingErrorCode.OutsideWorkingHours));
    }

    [TestCase(UserRole.Student)]
    [TestCase(UserRole.Teacher)]
    public void WorkingHours_AppliesToBothRoles(UserRole role)
    {
        var user = new User(Guid.NewGuid(), "Пользователь", role);
        var rule = new WorkingHoursRule(TestData.Calendar);

        var inside = rule.Check(new BookingRequest(user, TestData.Wednesday(8, 9)), TestData.Now);
        var outside = rule.Check(new BookingRequest(user, TestData.Wednesday(7, 8)), TestData.Now);

        Assert.That(inside, Is.Null);
        Assert.That(outside?.Code, Is.EqualTo(BookingErrorCode.OutsideWorkingHours));
    }

    [Test]
    public void Policy_ReturnsFirstViolatedRule()
    {
        var pastAndLong = new TimeSlot(TestData.Now.AddHours(-5), TestData.Now);
        var request = new BookingRequest(TestData.Student(), pastAndLong);

        var error = TestData.Policy.Check(request, TestData.Now);

        Assert.That(error?.Code, Is.EqualTo(BookingErrorCode.InPast));
    }

    [TestCase(7, 11, BookingErrorCode.TooLong)]
    [TestCase(7, 8, BookingErrorCode.WeekendNotAllowed)]
    [TestCase(10, 11, BookingErrorCode.WeekendNotAllowed)]
    public void Policy_PreservesExistingRulesAndTheirPrecedence(
        int startHour, int endHour, BookingErrorCode expectedCode)
    {
        var slot = new TimeSlot(TestData.Local(2026, 12, 5, startHour), TestData.Local(2026, 12, 5, endHour));
        var request = new BookingRequest(TestData.Student(), slot);

        var error = TestData.Policy.Check(request, TestData.Now);

        Assert.That(error?.Code, Is.EqualTo(expectedCode));
    }

    [Test]
    public void Policy_AllowsTeacherOnSaturdayWithinWorkingHours()
    {
        var slot = new TimeSlot(Saturday, Saturday.AddHours(1));
        var request = new BookingRequest(TestData.Teacher(), slot);

        var error = TestData.Policy.Check(request, TestData.Now);

        Assert.That(error, Is.Null);
    }

    [Test]
    public void Policy_RejectsSlotOutsideWorkingHours_WhenOtherRulesAllowIt()
    {
        var request = new BookingRequest(TestData.Teacher(), TestData.Wednesday(21, 23));

        var error = TestData.Policy.Check(request, TestData.Now);

        Assert.That(error?.Code, Is.EqualTo(BookingErrorCode.OutsideWorkingHours));
    }
}
