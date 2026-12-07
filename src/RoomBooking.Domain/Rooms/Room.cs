using System.Diagnostics.CodeAnalysis;
using RoomBooking.Domain.Results;
using RoomBooking.Domain.Rules;
using RoomBooking.Domain.Scheduling;
using RoomBooking.Domain.Users;

namespace RoomBooking.Domain.Rooms;

/// <summary>
/// Аудитория вместе с её бронями — корень агрегата.
/// Главный инвариант: брони одной аудитории не пересекаются по времени.
/// Все изменения броней проходят через методы этого класса.
/// </summary>
public sealed class Room
{
    private readonly List<Booking> _bookings;

    public Room(Guid id, string name, int capacity)
        : this(id, name, capacity, Array.Empty<Booking>())
    {
    }

    /// <summary>
    /// Восстановление аудитории из хранилища вместе с уже существующими бронями.
    /// </summary>
    public Room(Guid id, string name, int capacity, IEnumerable<Booking> bookings)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Room name must not be empty", nameof(name));
        if (capacity <= 0)
            throw new ArgumentOutOfRangeException(nameof(capacity), "Capacity must be positive");

        Id = id;
        Name = name;
        Capacity = capacity;
        _bookings = bookings.ToList();

        if (_bookings.Any(booking => booking.RoomId != id))
            throw new ArgumentException("All bookings must belong to this room", nameof(bookings));
    }

    public Guid Id { get; }
    public string Name { get; }
    public int Capacity { get; }
    public IReadOnlyList<Booking> Bookings => _bookings;

    public BookingResult Book(User user, TimeSlot slot, BookingPolicy policy, DateTime now) =>
        BookSeries(user, new[] { slot }, policy, now);

    /// <summary>
    /// Бронирует все слоты или ни одного: если хотя бы один недопустим, аудитория не меняется.
    /// Брони с более низким приоритетом в этих слотах вытесняются.
    /// </summary>
    public BookingResult BookSeries(
        User user,
        IReadOnlyCollection<TimeSlot> slots,
        BookingPolicy policy,
        DateTime now)
    {
        var error = FindSeriesError(user, slots, policy, now);
        if (error is not null)
            return BookingResult.Failure(error);

        var displaced = slots
            .SelectMany(slot => FindConflicts(slot, except: null))
            .Distinct()
            .ToList();
        displaced.ForEach(booking => _bookings.Remove(booking));

        var created = slots.Select(slot => new Booking(Guid.NewGuid(), Id, user, slot)).ToList();
        _bookings.AddRange(created);

        return BookingResult.Success(created, displaced);
    }

    public BookingResult Reschedule(
        Guid bookingId,
        User user,
        TimeSlot newSlot,
        BookingPolicy policy,
        DateTime now)
    {
        if (!TryFindBooking(bookingId, out var booking))
            return BookingResult.Failure(BookingError.BookingNotFound(bookingId));
        if (!booking.IsOwnedBy(user))
            return BookingResult.Failure(BookingError.NotOwner(bookingId));

        var error = FindSlotError(user, newSlot, policy, now, except: booking);
        if (error is not null)
            return BookingResult.Failure(error);

        var displaced = FindConflicts(newSlot, except: booking).ToList();
        displaced.ForEach(conflict => _bookings.Remove(conflict));
        booking.MoveTo(newSlot);

        return BookingResult.Success(new[] { booking }, displaced);
    }

    public OperationResult Cancel(Guid bookingId, User user)
    {
        if (!TryFindBooking(bookingId, out var booking))
            return OperationResult.Failure(BookingError.BookingNotFound(bookingId));
        if (!booking.IsOwnedBy(user))
            return OperationResult.Failure(BookingError.NotOwner(bookingId));

        _bookings.Remove(booking);
        return OperationResult.Success();
    }

    public IReadOnlyList<Booking> GetBookingsOn(DateOnly day) =>
        _bookings
            .Where(booking => DateOnly.FromDateTime(booking.Slot.Start) == day)
            .OrderBy(booking => booking.Slot.Start)
            .ToList();

    public IReadOnlyList<TimeSlot> GetFreeSlots(TimeSlot period)
    {
        var occupiedSlots = FindConflicts(period, except: null)
            .Select(booking => booking.Slot)
            .OrderBy(slot => slot.Start);
        var freeSlots = new List<TimeSlot>();
        var freeStart = period.Start;

        foreach (var occupied in occupiedSlots)
        {
            if (freeStart < occupied.Start)
                freeSlots.Add(new TimeSlot(freeStart, occupied.Start));

            if (freeStart < occupied.End)
                freeStart = occupied.End < period.End ? occupied.End : period.End;
        }

        if (freeStart < period.End)
            freeSlots.Add(new TimeSlot(freeStart, period.End));

        return freeSlots;
    }

    private BookingError? FindSeriesError(
        User user,
        IReadOnlyCollection<TimeSlot> slots,
        BookingPolicy policy,
        DateTime now)
    {
        var checkedSlots = new List<TimeSlot>();
        foreach (var slot in slots)
        {
            var overlapping = checkedSlots.FirstOrDefault(previous => previous.Overlaps(slot));
            var error = overlapping is not null
                ? BookingError.Overlap(overlapping)
                : FindSlotError(user, slot, policy, now, except: null);
            if (error is not null)
                return error;

            checkedSlots.Add(slot);
        }

        return null;
    }

    private BookingError? FindSlotError(
        User user,
        TimeSlot slot,
        BookingPolicy policy,
        DateTime now,
        Booking? except)
    {
        var policyError = policy.Check(new BookingRequest(user, slot), now);
        if (policyError is not null)
            return policyError;

        var blocking = FindConflicts(slot, except)
            .FirstOrDefault(conflict => !user.HasPriorityOver(conflict.Owner));
        return blocking is null ? null : BookingError.Overlap(blocking.Slot);
    }

    private IEnumerable<Booking> FindConflicts(TimeSlot slot, Booking? except) =>
        _bookings.Where(booking => !booking.Equals(except) && booking.Slot.Overlaps(slot));

    private bool TryFindBooking(Guid bookingId, [NotNullWhen(true)] out Booking? booking)
    {
        booking = _bookings.FirstOrDefault(candidate => candidate.Id == bookingId);
        return booking is not null;
    }
}
