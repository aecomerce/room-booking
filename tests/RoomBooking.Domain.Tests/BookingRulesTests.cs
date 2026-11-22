using RoomBooking.Domain.Results;
using RoomBooking.Domain.Rules;
using RoomBooking.Domain.Scheduling;

namespace RoomBooking.Domain.Tests;

[TestFixture]
public class BookingRulesTests
{
    private static readonly DateTime Saturday = new(2026, 12, 5, 10, 0, 0);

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

        var error = new StudentWeekdaysOnlyRule().Check(request, TestData.Now);

        Assert.That(error?.Code, Is.EqualTo(BookingErrorCode.WeekendNotAllowed));
    }

    [Test]
    public void StudentWeekdaysOnly_AllowsTeacherOnSaturday()
    {
        var slot = new TimeSlot(Saturday, Saturday.AddHours(2));
        var request = new BookingRequest(TestData.Teacher(), slot);

        var error = new StudentWeekdaysOnlyRule().Check(request, TestData.Now);

        Assert.That(error, Is.Null);
    }

    [Test]
    public void StudentWeekdaysOnly_RejectsSlotCrossingIntoSaturday()
    {
        var fridayEvening = new DateTime(2026, 12, 4, 23, 0, 0);
        var slot = new TimeSlot(fridayEvening, fridayEvening.AddHours(2));
        var request = new BookingRequest(TestData.Student(), slot);

        var error = new StudentWeekdaysOnlyRule().Check(request, TestData.Now);

        Assert.That(error?.Code, Is.EqualTo(BookingErrorCode.WeekendNotAllowed));
    }

    [Test]
    public void StudentWeekdaysOnly_AllowsSlotEndingExactlyAtMidnight()
    {
        var fridayEvening = new DateTime(2026, 12, 4, 22, 0, 0);
        var slot = new TimeSlot(fridayEvening, fridayEvening.AddHours(2));
        var request = new BookingRequest(TestData.Student(), slot);

        var error = new StudentWeekdaysOnlyRule().Check(request, TestData.Now);

        Assert.That(error, Is.Null);
    }

    [Test]
    public void Policy_ReturnsFirstViolatedRule()
    {
        var pastAndLong = new TimeSlot(TestData.Now.AddHours(-5), TestData.Now);
        var request = new BookingRequest(TestData.Student(), pastAndLong);

        var error = BookingPolicy.CreateDefault().Check(request, TestData.Now);

        Assert.That(error?.Code, Is.EqualTo(BookingErrorCode.InPast));
    }
}
