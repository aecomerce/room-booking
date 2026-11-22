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
        var moment = new DateTime(2026, 12, 2, 10, 0, 0);

        Assert.Throws<ArgumentException>(() => _ = new TimeSlot(moment, moment));
    }

    [Test]
    public void TryCreate_ReturnsNull_WhenEndIsBeforeStart()
    {
        var start = new DateTime(2026, 12, 2, 12, 0, 0);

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
        var slots = Recurrence.Weekly(TestData.Wednesday(10, 12), occurrences: 3);

        Assert.That(slots.Count, Is.EqualTo(3));
        Assert.That(slots[2].Start, Is.EqualTo(new DateTime(2026, 12, 16, 10, 0, 0)));
    }
}
