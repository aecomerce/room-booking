using RoomBooking.Domain.Scheduling;
using RoomBooking.Domain.Users;

namespace RoomBooking.Domain.Rules;

public sealed record BookingRequest(User User, TimeSlot Slot);
