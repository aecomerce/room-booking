using RoomBooking.Domain.Rooms;
using RoomBooking.Domain.Rules;
using RoomBooking.Domain.Scheduling;
using RoomBooking.Domain.Users;

namespace RoomBooking.Domain.Tests;

internal static class TestData
{
    // Вторник, 1 декабря 2026, 09:00
    public static readonly UniversityCalendar Calendar = new(TimeZoneInfo.FindSystemTimeZoneById("Asia/Yekaterinburg"));
    public static readonly DateTime Now = Local(2026, 12, 1, 9);

    public static DateTime Local(int year, int month, int day, int hour = 0) =>
        new DateTimeOffset(year, month, day, hour, 0, 0, TimeSpan.FromHours(5)).UtcDateTime;

    public static readonly BookingPolicy Policy = BookingPolicy.CreateDefault(Calendar);

    public static User Student(string name = "Студент") =>
        new(Guid.NewGuid(), name, UserRole.Student);

    public static User Teacher(string name = "Преподаватель") =>
        new(Guid.NewGuid(), name, UserRole.Teacher);

    public static Room Room() => new(Guid.NewGuid(), "Р-401", 30);

    /// <summary>
    /// Слот в среду, 2 декабря 2026, с указанного часа по указанный.
    /// </summary>
    public static TimeSlot Wednesday(int fromHour, int toHour)
    {
        var wednesday = Local(2026, 12, 2);
        return new TimeSlot(wednesday.AddHours(fromHour), wednesday.AddHours(toHour));
    }
}
