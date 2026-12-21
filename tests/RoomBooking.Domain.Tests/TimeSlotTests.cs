using RoomBooking.Domain.Scheduling;

namespace RoomBooking.Domain.Tests;

[TestFixture]
public class TimeSlotTests
{
    [Test]
    public void Overlaps_WhenIntervalsIntersect()
    {
        var slot = TestData.Wednesday(10, 12);

        Assert.That(slot.Overlaps(TestData.Wednesday(11, 13)), Is.True);
    }

    [Test]
    public void DoesNotOverlap_WhenAdjacent()
    {
        var slot = TestData.Wednesday(10, 12);

        Assert.That(slot.Overlaps(TestData.Wednesday(12, 14)), Is.False);
    }

    [Test]
    public void Overlaps_WhenOneContainsAnother()
    {
        var slot = TestData.Wednesday(9, 15);

        Assert.That(slot.Overlaps(TestData.Wednesday(10, 11)), Is.True);
    }

    [Test]
    public void Constructor_Throws_WhenEndIsNotAfterStart()
    {
        var moment = TestData.Local(2026, 12, 2, 10);

        Assert.Throws<ArgumentException>(() => _ = new TimeSlot(moment, moment));
    }

    [Test]
    public void TryCreate_ReturnsNull_WhenEndIsBeforeStart()
    {
        var start = TestData.Local(2026, 12, 2, 12);

        Assert.That(TimeSlot.TryCreate(start, start.AddHours(-1)), Is.Null);
    }

    [Test]
    public void Slots_WithSameBounds_AreEqual()
    {
        Assert.That(TestData.Wednesday(10, 12), Is.EqualTo(TestData.Wednesday(10, 12)));
    }

    [Test]
    public void Weekly_ShiftsEachSlotBySevenDays()
    {
        var error = Recurrence.TryWeekly(TestData.Wednesday(10, 12), 3, TestData.Calendar, out var slots);

        Assert.That(error, Is.Null);

        Assert.That(slots.Count, Is.EqualTo(3));
        Assert.That(slots[2].Start, Is.EqualTo(TestData.Local(2026, 12, 16, 10)));
    }
}
