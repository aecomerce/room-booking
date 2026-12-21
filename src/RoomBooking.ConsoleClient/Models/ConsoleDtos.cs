using RoomBooking.Domain.Rooms;
using RoomBooking.Domain.Scheduling;
using RoomBooking.Domain.Users;

namespace RoomBooking.ConsoleClient.Models
{
    public sealed record UserDto(Guid Id, string Name, string RoleLabel)
    {
        public static UserDto FromDomain(User user) =>
            new(
                user.Id,
                user.Name,
                user.Role == UserRole.Teacher ? "Преподаватель" : "Студент");
    }

    public sealed record RoomDto(Guid Id, string Name, int Capacity)
    {
        public static RoomDto FromDomain(Room room) => new(room.Id, room.Name, room.Capacity);
    }

    public sealed record BookingDto(
        Guid Id,
        string OwnerName,
        string OwnerRoleLabel,
        DateTime Start,
        DateTime End,
        bool IsMine)
    {
        public static BookingDto FromDomain(Booking booking, Guid currentUserId, UniversityCalendar calendar) =>
            new(
                booking.Id,
                booking.Owner.Name,
                booking.Owner.Role == UserRole.Teacher ? "Преподаватель" : "Студент",
                calendar.ToLocal(booking.Slot.Start),
                calendar.ToLocal(booking.Slot.End),
                booking.Owner.Id == currentUserId);
    }
}
