using RoomBooking.Application.Bookings;
using RoomBooking.ConsoleClient.Models;
using RoomBooking.ConsoleClient.Services;
using RoomBooking.Domain.Rooms;
using RoomBooking.Domain.Scheduling;
using RoomBooking.ConsoleClient.Logging;

namespace RoomBooking.ConsoleClient.Ui
{
    public sealed class ConsoleMenu
    {
        private readonly BookingService _bookingService;
        private readonly UserDirectory _userDirectory;
        private readonly FileErrorLogger _errorLogger;
        private readonly UniversityCalendar _calendar;
        private UserDto? _currentUser;

        public ConsoleMenu(BookingService bookingService, UserDirectory userDirectory,
            UniversityCalendar calendar, FileErrorLogger? errorLogger = null)
        {
            _bookingService = bookingService;
            _userDirectory = userDirectory;
            _calendar = calendar;
            _errorLogger = errorLogger ?? new FileErrorLogger("roombooking-errors.log");
        }

        public void Run()
        {
            Console.WriteLine("=== Система бронирования аудиторий ===");
            Console.WriteLine($"Время университета ({_calendar.TimeZoneId})");
            if (!SelectUser())
            {
                Console.WriteLine("Выход из программы.");
                return;
            }

            while (true)
            {
                PrintMenu();
                var choice = ConsoleInput.ReadInt("Выберите действие", 0, 7);
                if (choice is null || choice == 0)
                {
                    Console.WriteLine("Выход из программы.");
                    return;
                }

                Console.WriteLine();

                try
                {
                    var shouldContinue = choice.Value switch
                    {
                        1 => SelectUser(),
                        2 => ShowRooms(),
                        3 => ShowRoomSchedule(),
                        4 => BookSingle(),
                        5 => BookSeries(),
                        6 => RescheduleBooking(),
                        7 => CancelBooking(),
                        _ => true
                    };

                    if (!shouldContinue)
                    {
                        Console.WriteLine("Выход из программы.");
                        return;
                    }
                }
                catch (Exception ex)
                {
                    _errorLogger.Log($"Ошибка при выполнении команды меню {choice}", ex);
                    Console.WriteLine("Произошла внутренняя ошибка при выполнении операции. Попробуйте повторить действие.");
                }

                Console.WriteLine();
            }
        }

        private void PrintMenu()
        {
            var userHeader = FormatUserLabel(_currentUser!);
            Console.WriteLine($"Текущий пользователь: {userHeader}");
            Console.WriteLine("1. Сменить пользователя");
            Console.WriteLine("2. Список аудиторий");
            Console.WriteLine("3. Расписание аудитории на день");
            Console.WriteLine("4. Забронировать аудиторию");
            Console.WriteLine("5. Забронировать серию (на N недель)");
            Console.WriteLine("6. Перенести свою бронь");
            Console.WriteLine("7. Отменить свою бронь");
            Console.WriteLine("0. Выход");
        }

        private static string FormatUserLabel(UserDto user) =>
        user.Name.Equals(user.RoleLabel, StringComparison.OrdinalIgnoreCase)
            ? user.Name
            : $"{user.Name} ({user.RoleLabel})";

        private bool SelectUser()
        {
            var users = _userDirectory.GetAvailableUsers().Select(UserDto.FromDomain).ToList();
            if (users.Count == 0)
            {
                Console.WriteLine("В базе данных не найдено ни одного пользователя.");
                return false;
            }

            Console.WriteLine("Выберите пользователя для входа:");
            for (var i = 0; i < users.Count; i++)
                Console.WriteLine($"{i + 1}. {FormatUserLabel(users[i])}");

            var choice = ConsoleInput.ReadInt("Номер пользователя", 1, users.Count);
            if (choice is null)
                return false;

            _currentUser = users[choice.Value - 1];
            Console.WriteLine($"Вы вошли как: {FormatUserLabel(_currentUser)}");
            return true;
        }

        private bool ShowRooms()
        {
            var rooms = _bookingService.GetRooms().Select(RoomDto.FromDomain).ToList();
            Console.WriteLine("Доступные аудитории:");
            for (var i = 0; i < rooms.Count; i++)
                Console.WriteLine($"{i + 1}. {rooms[i].Name} (вместимость: {rooms[i].Capacity} чел.)");
            return true;
        }

        private (bool Completed, Room? Room) PickRoom()
        {
            var rooms = _bookingService.GetRooms();
            if (rooms.Count == 0)
            {
                Console.WriteLine("Аудитории не найдены.");
                return (true, null);
            }

            for (var i = 0; i < rooms.Count; i++)
            {
                var dto = RoomDto.FromDomain(rooms[i]);
                Console.WriteLine($"{i + 1}. {dto.Name} (вместимость: {dto.Capacity} чел.)");
            }

            var choice = ConsoleInput.ReadInt("Выберите номер аудитории", 1, rooms.Count);
            if (choice is null)
                return (false, null);

            return (true, rooms[choice.Value - 1]);
        }

        private bool ShowRoomSchedule()
        {
            var (completed, room) = PickRoom();
            if (!completed)
                return false;
            if (room is null)
                return true;

            var date = ConsoleInput.ReadDate("Введите дату");
            if (date is null)
                return false;

            PrintBookingsForDay(room, date.Value, GetSchedule(room, date.Value));
            return true;
        }

        private IReadOnlyList<Booking> GetSchedule(Room room, DateOnly date) =>
            _bookingService.GetSchedule(room.Id, date) ?? Array.Empty<Booking>();

        private void PrintBookingsForDay(Room room, DateOnly date, IReadOnlyList<Booking> schedule)
        {
            var bookings = schedule
                .Select(b => BookingDto.FromDomain(b, _currentUser!.Id, _calendar))
                .ToList();

            Console.WriteLine($"Расписание для «{room.Name}» на {date:dd.MM.yyyy}:");
            if (bookings.Count == 0)
            {
                Console.WriteLine("  Свободно весь день.");
                return;
            }

            for (var i = 0; i < bookings.Count; i++)
            {
                var b = bookings[i];
                var ownerLabel = b.OwnerName.Equals(b.OwnerRoleLabel, StringComparison.OrdinalIgnoreCase)
                    ? b.OwnerName
                    : $"{b.OwnerName} ({b.OwnerRoleLabel})";
                var mark = b.IsMine ? " [МОЯ БРОНЬ]" : string.Empty;
                Console.WriteLine($"  {i + 1}. {b.Start:HH:mm}–{b.End:HH:mm} | {ownerLabel}{mark}");
            }
        }

        private bool BookSingle()
        {
            var (completed, room) = PickRoom();
            if (!completed)
                return false;
            if (room is null)
                return true;

            var date = ConsoleInput.ReadDate("Дата бронирования");
            if (date is null)
                return false;

            var startTime = ConsoleInput.ReadTime("Время начала");
            if (startTime is null)
                return false;

            var endTime = ConsoleInput.ReadTime("Время окончания");
            if (endTime is null)
                return false;

            if (!TryGetUtcRange(date.Value, startTime.Value, endTime.Value, out var start, out var end))
                return true;

            var result = _bookingService.Book(room.Id, _currentUser!.Id, start, end);
            if (!result.IsSuccess)
            {
                Console.WriteLine(ErrorFormatter.Format(result.Error!));
                return true;
            }

            Console.WriteLine($"Успешно забронировано: {room.Name}, {date:dd.MM.yyyy} {startTime:HH:mm}–{endTime:HH:mm}.");
            return true;
        }

        private bool BookSeries()
        {
            var (completed, room) = PickRoom();
            if (!completed)
                return false;
            if (room is null)
                return true;

            var date = ConsoleInput.ReadDate("Дата первой брони");
            if (date is null)
                return false;

            var startTime = ConsoleInput.ReadTime("Время начала");
            if (startTime is null)
                return false;

            var endTime = ConsoleInput.ReadTime("Время окончания");
            if (endTime is null)
                return false;

            var weeks = ConsoleInput.ReadInt("Количество недель", 1, Recurrence.MaxWeeks);
            if (weeks is null)
                return false;

            if (!TryGetUtcRange(date.Value, startTime.Value, endTime.Value, out var start, out var end))
                return true;

            var result = _bookingService.BookWeekly(room.Id, _currentUser!.Id, start, end, weeks.Value);
            if (!result.IsSuccess)
            {
                Console.WriteLine(ErrorFormatter.Format(result.Error!));
                return true;
            }

            Console.WriteLine($"Серия успешно создана ({result.Created.Count} нед.) для «{room.Name}».");
            return true;
        }

        private bool RescheduleBooking()
        {
            var (completed, room) = PickRoom();
            if (!completed)
                return false;
            if (room is null)
                return true;

            var date = ConsoleInput.ReadDate("Дата текущей брони");
            if (date is null)
                return false;

            var bookings = GetSchedule(room, date.Value);
            if (bookings.Count == 0)
            {
                Console.WriteLine("На эту дату броней нет.");
                return true;
            }

            PrintBookingsForDay(room, date.Value, bookings);
            var choice = ConsoleInput.ReadInt("Выберите номер брони для переноса", 1, bookings.Count);
            if (choice is null)
                return false;

            var selected = bookings[choice.Value - 1];

            var newDate = ConsoleInput.ReadDate("Новая дата");
            if (newDate is null)
                return false;

            var newStartTime = ConsoleInput.ReadTime("Новое время начала");
            if (newStartTime is null)
                return false;

            var newEndTime = ConsoleInput.ReadTime("Новое время окончания");
            if (newEndTime is null)
                return false;

            if (!TryGetUtcRange(newDate.Value, newStartTime.Value, newEndTime.Value, out var start, out var end))
                return true;

            var result = _bookingService.Reschedule(room.Id, selected.Id, _currentUser!.Id, start, end);

            if (!result.IsSuccess)
            {
                Console.WriteLine(ErrorFormatter.Format(result.Error!));
                return true;
            }

            Console.WriteLine("Бронь успешно перенесена.");
            return true;
        }

        private bool TryGetUtcRange(DateOnly date, TimeOnly start, TimeOnly end,
            out DateTime utcStart, out DateTime utcEnd)
        {
            var validStart = _calendar.TryToUtc(date.ToDateTime(start), out utcStart);
            var validEnd = _calendar.TryToUtc(date.ToDateTime(end), out utcEnd);
            if (validStart && validEnd)
                return true;

            Console.WriteLine("Ошибка: местное время неоднозначно, не существует или выходит за допустимый диапазон.");
            return false;
        }

        private bool CancelBooking()
        {
            var (completed, room) = PickRoom();
            if (!completed)
                return false;
            if (room is null)
                return true;

            var date = ConsoleInput.ReadDate("Дата брони для отмены");
            if (date is null)
                return false;

            var bookings = GetSchedule(room, date.Value);
            if (bookings.Count == 0)
            {
                Console.WriteLine("На эту дату броней нет.");
                return true;
            }

            PrintBookingsForDay(room, date.Value, bookings);
            var choice = ConsoleInput.ReadInt("Выберите номер брони для отмены", 1, bookings.Count);
            if (choice is null)
                return false;

            var selected = bookings[choice.Value - 1];

            var result = _bookingService.Cancel(room.Id, selected.Id, _currentUser!.Id);
            if (!result.IsSuccess)
            {
                Console.WriteLine(ErrorFormatter.Format(result.Error!));
                return true;
            }

            Console.WriteLine("Бронь успешно отменена.");
            return true;
        }
    }
}
