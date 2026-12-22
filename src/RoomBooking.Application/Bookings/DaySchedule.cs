using RoomBooking.Domain.Rooms;
using RoomBooking.Domain.Scheduling;

namespace RoomBooking.Application.Bookings;

public sealed record DaySchedule(IReadOnlyList<Booking> Bookings, IReadOnlyList<TimeSlot> FreeSlots);
