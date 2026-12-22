using System.Runtime.CompilerServices;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RoomBooking.Application.Abstractions;
using RoomBooking.Application.Bookings;
using RoomBooking.Application.Notifications;
using RoomBooking.Domain.Rooms;

namespace RoomBooking.Infrastructure;

public sealed class SqliteRoomRepository : IRoomRepository
{
    private readonly RoomBookingDbContext _db;
    // Версия относится к загруженному экземпляру, даже если его сохраняет другой репозиторий.
    private static readonly ConditionalWeakTable<Room, RoomVersion> Versions = new();
    private sealed record RoomVersion(int Value);

    public SqliteRoomRepository(RoomBookingDbContext db) => _db = db;

    private IQueryable<RoomRecord> RoomsWithBookings => _db.Rooms.AsNoTracking()
        .Include(room => room.Bookings).ThenInclude(booking => booking.Owner);

    public Room? FindById(Guid roomId) => SqliteContention.Read(() =>
    {
        var record = RoomsWithBookings.SingleOrDefault(room => room.Id == roomId);
        return record is null ? null : Restore(record);
    });

    public IReadOnlyList<Room> GetAll() => SqliteContention.Read(() =>
        RoomsWithBookings.OrderBy(room => room.Name).ThenBy(room => room.Id)
            .AsEnumerable().Select(Restore).ToList());

    public IReadOnlyList<ActiveBooking> GetActiveBookings(Guid userId, DateTime utcNow) => SqliteContention.Read(() =>
        (from booking in _db.Set<BookingRecord>().AsNoTracking()
         where booking.OwnerId == userId && booking.End > utcNow
         join room in _db.Rooms.AsNoTracking() on booking.RoomId equals room.Id
         orderby booking.Start, booking.Id
         select new ActiveBooking(booking.Id, room.Id, room.Name, booking.Start, booking.End)).ToList());

    private static Room Restore(RoomRecord record)
    {
        var room = record.ToRoom();
        Versions.Add(room, new RoomVersion(record.Revision));
        return room;
    }

    public void Save(Room room) => SaveCore(room, Array.Empty<DisplacementNotification>());

    public void Save(Room room, IReadOnlyList<DisplacementNotification> notifications)
    {
        try
        {
            SaveCore(room, notifications);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new BookingWriteConflictException(ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqliteException sqlite && SqliteContention.IsTemporary(sqlite))
        {
            throw new BookingWriteConflictException(ex);
        }
        catch (SqliteException ex) when (SqliteContention.IsTemporary(ex))
        {
            throw new BookingWriteConflictException(ex);
        }
    }

    private void SaveCore(Room room, IReadOnlyList<DisplacementNotification> notifications)
    {
        try
        {
            using var transaction = _db.Database.BeginTransaction();
            var record = _db.Rooms.Include(candidate => candidate.Bookings)
                .SingleOrDefault(candidate => candidate.Id == room.Id);
            if (Versions.TryGetValue(room, out var version) && record?.Revision != version.Value)
                throw new DbUpdateConcurrencyException("Room was changed after it was loaded");

            if (record is null)
            {
                record = new RoomRecord { Id = room.Id };
                _db.Rooms.Add(record);
            }

            record.Name = room.Name;
            record.Capacity = room.Capacity;
            record.Revision++;
            AddMissingOwners(room);
            var existing = record.Bookings.ToDictionary(booking => booking.Id);
            foreach (var booking in room.Bookings)
            {
                if (!existing.Remove(booking.Id, out var row))
                {
                    row = new BookingRecord { Id = booking.Id, RoomId = room.Id };
                    _db.Add(row);
                }

                row.OwnerId = booking.Owner.Id;
                row.Start = booking.Slot.Start;
                row.End = booking.Slot.End;
            }

            _db.RemoveRange(existing.Values);
            _db.Notifications.AddRange(notifications);
            _db.SaveChanges();
            transaction.Commit();
            Versions.AddOrUpdate(room, new RoomVersion(record.Revision));
        }
        finally
        {
            _db.ChangeTracker.Clear();
        }
    }

    private void AddMissingOwners(Room room)
    {
        var owners = room.Bookings.Select(booking => booking.Owner).DistinctBy(owner => owner.Id).ToList();
        if (owners.Count == 0)
            return;

        var ids = owners.Select(owner => owner.Id).ToArray();
        var known = _db.Users.Where(user => ids.Contains(user.Id)).Select(user => user.Id).ToHashSet();
        foreach (var owner in owners.Where(owner => !known.Contains(owner.Id)))
            _db.Users.Add(new UserRecord { Id = owner.Id, Name = owner.Name, Role = owner.Role });
    }
}
