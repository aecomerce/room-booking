using RoomBooking.Application.Abstractions;
using RoomBooking.Domain.Rooms;

namespace RoomBooking.ConsoleClient.Notifications
{
    public sealed class ConsoleNotificationSender : INotificationSender
    {
        public void NotifyDisplaced(Booking displacedBooking)
        {
            var previousColor = Console.ForegroundColor;
            Console.ForegroundColor = ConsoleColor.Yellow;

            Console.WriteLine();
            Console.WriteLine("============================================================");
            Console.WriteLine("[УВЕДОМЛЕНИЕ О ВЫТЕСНЕНИИ БРОНИ]");
            Console.WriteLine($"Владелец: {displacedBooking.Owner.Name}");
            Console.WriteLine($"Время:    {displacedBooking.Slot.Start:dd.MM.yyyy HH:mm} - {displacedBooking.Slot.End:HH:mm}");
            Console.WriteLine("Причина:  бронь вытеснена бронью преподавателя.");
            Console.WriteLine("============================================================");
            Console.WriteLine();

            Console.ForegroundColor = previousColor;
        }
    }
}
