using RoomBooking.Application.Abstractions;
using RoomBooking.Domain.Rooms;
using RoomBooking.Domain.Scheduling;

namespace RoomBooking.ConsoleClient.Notifications
{
    public sealed class ConsoleNotificationSender(UniversityCalendar calendar) : INotificationSender
    {
        public void NotifyDisplaced(Booking displacedBooking)
        {
            var previousColor = Console.ForegroundColor;
            Console.ForegroundColor = ConsoleColor.Yellow;

            Console.WriteLine();
            Console.WriteLine("============================================================");
            Console.WriteLine("[УВЕДОМЛЕНИЕ О ВЫТЕСНЕНИИ БРОНИ]");
            Console.WriteLine($"Владелец: {displacedBooking.Owner.Name}");
            var start = calendar.ToLocal(displacedBooking.Slot.Start);
            var end = calendar.ToLocal(displacedBooking.Slot.End);
            Console.WriteLine($"Время:    {start:dd.MM.yyyy HH:mm} - {end:dd.MM.yyyy HH:mm} ({calendar.TimeZoneId})");
            Console.WriteLine("Причина:  бронь вытеснена бронью преподавателя.");
            Console.WriteLine("============================================================");
            Console.WriteLine();

            Console.ForegroundColor = previousColor;
        }
    }
}
