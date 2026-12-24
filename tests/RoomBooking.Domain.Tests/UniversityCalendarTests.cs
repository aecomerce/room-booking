using RoomBooking.Domain.Results;
using RoomBooking.Domain.Rules;
using RoomBooking.Domain.Scheduling;

namespace RoomBooking.Domain.Tests;

[TestFixture]
public class UniversityCalendarTests
{
    private static readonly UniversityCalendar NewYork = new(TimeZoneInfo.FindSystemTimeZoneById("America/New_York"));

    [TestCase(DateTimeKind.Unspecified)]
    [TestCase(DateTimeKind.Local)]
    public void TimeSlot_RequiresUtc(DateTimeKind kind)
    {
        var invalid = DateTime.SpecifyKind(TestData.Now, kind);
        Assert.Throws<ArgumentException>(() => new TimeSlot(invalid, TestData.Now.AddHours(1)));
        Assert.Throws<ArgumentException>(() => new TimeSlot(TestData.Now, invalid.AddHours(1)));
    }

    [TestCase(2027, 3, 14, 23)]
    [TestCase(2027, 11, 7, 25)]
    public void GetDayPeriod_ConvertsBothLocalMidnights(int year, int month, int day, int hours)
    {
        var date = new DateOnly(year, month, day);
        var period = NewYork.GetDayPeriod(date)!;

        Assert.That(period.Duration, Is.EqualTo(TimeSpan.FromHours(hours)));
        Assert.That(NewYork.ToLocal(period.Start), Is.EqualTo(date.ToDateTime(TimeOnly.MinValue)));
        Assert.That(NewYork.ToLocal(period.End), Is.EqualTo(date.AddDays(1).ToDateTime(TimeOnly.MinValue)));
    }

    [Test]
    public void Weekly_PreservesLocalHoursAcrossSeasonalChange()
    {
        var first = new TimeSlot(
            new DateTime(2027, 3, 7, 15, 0, 0, DateTimeKind.Utc),
            new DateTime(2027, 3, 7, 16, 0, 0, DateTimeKind.Utc));
        var error = Recurrence.TryWeekly(first, 2, NewYork, out var slots);

        Assert.That(error, Is.Null);
        Assert.That(slots.Count, Is.EqualTo(2));
        Assert.That(slots[1].Start, Is.EqualTo(new DateTime(2027, 3, 14, 14, 0, 0, DateTimeKind.Utc)));
        Assert.That(slots[1].End, Is.EqualTo(new DateTime(2027, 3, 14, 15, 0, 0, DateTimeKind.Utc)));
    }

    [TestCase(3, 7, 1, 2, 30)]
    [TestCase(3, 7, 2, 3, 30)]
    [TestCase(3, 7, 1, 3, 30)]
    [TestCase(10, 31, 0, 1, 30)]
    [TestCase(10, 31, 1, 2, 30)]
    [TestCase(10, 31, 0, 2, 30)]
    public void Weekly_RejectsGapOrRepeatedHourAtBoundaryOrWithinSlot(
        int month, int day, int startHour, int endHour, int endMinute)
    {
        Assert.That(NewYork.TryToUtc(new DateTime(2027, month, day, startHour, 0, 0), out var start), Is.True);
        Assert.That(NewYork.TryToUtc(new DateTime(2027, month, day, endHour, endMinute, 0), out var end), Is.True);
        var error = Recurrence.TryWeekly(new TimeSlot(start, end), 2, NewYork, out var slots);

        Assert.That(error?.Code, Is.EqualTo(BookingErrorCode.InvalidLocalTime));
        Assert.That(slots, Is.Empty);
    }

    [TestCase(3, 14, 2)]
    [TestCase(11, 7, 1)]
    public void LocalInput_RejectsNonexistentAndAmbiguousTime(int month, int day, int hour) =>
        Assert.That(NewYork.TryToUtc(new DateTime(2027, month, day, hour, 30, 0), out _), Is.False);

    [Test]
    public void PastRule_RejectsOneTickBeforeNowAndAllowsEquality()
    {
        var slot = TestData.Wednesday(10, 11);
        var request = new BookingRequest(TestData.Student(), slot);

        Assert.That(TestData.Policy.Check(request, slot.Start), Is.Null);
        Assert.That(TestData.Policy.Check(request, slot.Start.AddTicks(1))?.Code, Is.EqualTo(BookingErrorCode.InPast));
    }
}
