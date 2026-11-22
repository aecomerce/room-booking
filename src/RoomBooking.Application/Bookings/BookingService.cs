using System.Diagnostics.CodeAnalysis;
using RoomBooking.Application.Abstractions;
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
    private readonly IRoomRepository _rooms;
    private readonly IUserRepository _users;
    private readonly IClock _clock;
    private readonly INotificationSender _notifications;
    private readonly BookingPolicy _policy;

    public BookingService(
        IRoomRepository rooms,
        IUserRepository users,
        IClock clock,
        INotificationSender notifications,
        BookingPolicy policy)
    {
        _rooms = rooms;
        _users = users;
        _clock = clock;
        _notifications = notifications;
        _policy = policy;
    }

    public IReadOnlyList<Room> GetRooms() => _rooms.GetAll();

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

        return ExecuteInRoom(roomId, userId, (room, user) =>
            room.BookSeries(user, Recurrence.Weekly(slot, weeks), _policy, _clock.Now));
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
            room.Reschedule(bookingId, user, slot, _policy, _clock.Now));
    }

    public OperationResult Cancel(Guid roomId, Guid bookingId, Guid userId)
    {
        if (!TryLoad(roomId, userId, out var room, out var user, out var lookupError))
            return OperationResult.Failure(lookupError);

        var result = room.Cancel(bookingId, user);
        if (result.IsSuccess)
            _rooms.Save(room);

        return result;
    }

    private BookingResult ExecuteInRoom(
        Guid roomId,
        Guid userId,
        Func<Room, User, BookingResult> action)
    {
        if (!TryLoad(roomId, userId, out var room, out var user, out var lookupError))
            return BookingResult.Failure(lookupError);

        var result = action(room, user);
        if (!result.IsSuccess)
            return result;

        _rooms.Save(room);
        foreach (var displaced in result.Displaced)
            _notifications.NotifyDisplaced(displaced);

        return result;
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
