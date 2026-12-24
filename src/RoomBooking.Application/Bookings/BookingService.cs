using System.Diagnostics.CodeAnalysis;
using RoomBooking.Application.Abstractions;
using RoomBooking.Application.Notifications;
using RoomBooking.Domain.Results;
using RoomBooking.Domain.Rooms;
using RoomBooking.Domain.Rules;
using RoomBooking.Domain.Scheduling;
using RoomBooking.Domain.Users;

namespace RoomBooking.Application.Bookings;

/// <summary>
/// Сценарии работы с бронями. Сам не принимает решений: находит объекты,
/// передаёт их в предметную модель и сохраняет результат.
/// </summary>
public sealed class BookingService
{
    private const int MaxWriteAttempts = 4;
    private readonly IRoomRepository _rooms;
    private readonly IUserRepository _users;
    private readonly IClock _clock;
    private readonly INotificationSender? _notifications;
    private readonly BookingPolicy _policy;
    private readonly UniversityCalendar _calendar;

    public BookingService(
        IRoomRepository rooms,
        IUserRepository users,
        IClock clock,
        INotificationSender? notifications,
        BookingPolicy policy,
        UniversityCalendar calendar)
    {
        _rooms = rooms;
        _users = users;
        _clock = clock;
        _notifications = notifications;
        _policy = policy;
        _calendar = calendar;
    }

    public IReadOnlyList<Room> GetRooms() => _rooms.GetAll();

    public IReadOnlyList<User> GetUsers() =>
        _users.GetAll().OrderBy(user => user.Name, StringComparer.Ordinal).ThenBy(user => user.Id).ToList();

    public bool UserExists(Guid userId) => _users.FindById(userId) is not null;

    public IReadOnlyList<ActiveBooking> GetActiveBookings(Guid userId) =>
        _rooms.GetActiveBookings(userId, _clock.UtcNow);

    public DateOnly CurrentUniversityDate => DateOnly.FromDateTime(_calendar.ToLocal(_clock.UtcNow));

    public IReadOnlyList<Booking>? GetSchedule(Guid roomId, DateOnly day) =>
        GetDaySchedule(roomId, day)?.Bookings;

    public DaySchedule? GetDaySchedule(Guid roomId, DateOnly day)
    {
        var room = _rooms.FindById(roomId);
        if (room is null)
            return null;

        var period = _calendar.GetDayPeriod(day);
        return period is null
            ? new DaySchedule(Array.Empty<Booking>(), Array.Empty<TimeSlot>())
            : new DaySchedule(room.GetBookingsIn(period), room.GetFreeSlots(period));
    }

    public (Booking? Booking, BookingError? Error) GetBooking(Guid roomId, Guid bookingId)
    {
        var room = _rooms.FindById(roomId);
        if (room is null)
            return (null, BookingError.RoomNotFound(roomId));

        var booking = room.Bookings.FirstOrDefault(candidate => candidate.Id == bookingId);
        return booking is null ? (null, BookingError.BookingNotFound(bookingId)) : (booking, null);
    }

    public BookingResult Book(Guid roomId, Guid userId, DateTime start, DateTime end) =>
        BookWeekly(roomId, userId, start, end, weeks: 1);

    public BookingResult BookWeekly(
        Guid roomId,
        Guid userId,
        DateTime start,
        DateTime end,
        int weeks)
    {
        var slot = TimeSlot.TryCreate(start, end);
        if (slot is null)
            return BookingResult.Failure(BookingError.InvalidTimeRange(start, end));

        var lengthError = Recurrence.ValidateWeeks(weeks);
        if (lengthError is not null)
            return BookingResult.Failure(lengthError);

        return ExecuteInRoom(roomId, userId, (room, user) =>
        {
            var now = _clock.UtcNow;
            if (weeks == 1)
                return room.Book(user, slot, _policy, now);

            var error = _policy.Check(new BookingRequest(user, slot), now);
            if (error is not null)
                return BookingResult.Failure(error);

            error = Recurrence.TryWeekly(slot, weeks, _calendar, out var slots);
            return error is null ? room.BookSeries(user, slots, _policy, now) : BookingResult.Failure(error);
        });
    }

    public BookingResult Reschedule(
        Guid roomId,
        Guid bookingId,
        Guid userId,
        DateTime newStart,
        DateTime newEnd)
    {
        var slot = TimeSlot.TryCreate(newStart, newEnd);
        if (slot is null)
            return BookingResult.Failure(BookingError.InvalidTimeRange(newStart, newEnd));

        return ExecuteInRoom(roomId, userId, (room, user) =>
            room.Reschedule(bookingId, user, slot, _policy, _clock.UtcNow));
    }

    public OperationResult Cancel(Guid roomId, Guid bookingId, Guid userId) =>
        ExecuteInRoom(roomId, userId, (room, user) => room.Cancel(bookingId, user),
            OperationResult.Failure, result => result.IsSuccess, _ => Array.Empty<Booking>());

    private BookingResult ExecuteInRoom(
        Guid roomId,
        Guid userId,
        Func<Room, User, BookingResult> action) =>
        ExecuteInRoom(roomId, userId, action, BookingResult.Failure,
            result => result.IsSuccess, result => result.Displaced);

    private TResult ExecuteInRoom<TResult>(
        Guid roomId,
        Guid userId,
        Func<Room, User, TResult> action,
        Func<BookingError, TResult> failure,
        Func<TResult, bool> succeeded,
        Func<TResult, IReadOnlyList<Booking>> getDisplaced)
    {
        for (var attempt = 0; attempt < MaxWriteAttempts; attempt++)
        {
            TResult result;
            IReadOnlyList<Booking> displaced;
            try
            {
                if (!TryLoad(roomId, userId, out var room, out var user, out var lookupError))
                    return failure(lookupError);

                result = action(room, user);
                if (!succeeded(result))
                    return result;

                displaced = getDisplaced(result);
                var createdUtc = _clock.UtcNow;
                var notifications = displaced.Select(booking => new DisplacementNotification(
                    Guid.NewGuid(), booking.Owner.Id, booking.Id, room.Id, room.Name,
                    booking.Slot.Start, booking.Slot.End, "DisplacedByHigherPriority", createdUtc)).ToArray();
                _rooms.Save(room, notifications);
            }
            catch (BookingWriteConflictException)
            {
                continue;
            }

            foreach (var booking in displaced)
                _notifications?.NotifyDisplaced(booking);

            return result;
        }

        return failure(BookingError.BookingStorageBusy());
    }

    private bool TryLoad(
        Guid roomId,
        Guid userId,
        [NotNullWhen(true)] out Room? room,
        [NotNullWhen(true)] out User? user,
        [NotNullWhen(false)] out BookingError? error)
    {
        room = _rooms.FindById(roomId);
        user = _users.FindById(userId);
        error = room is null ? BookingError.RoomNotFound(roomId)
            : user is null ? BookingError.UserNotFound(userId)
            : null;

        return error is null;
    }
}
