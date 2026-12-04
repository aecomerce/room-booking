using RoomBooking.Application.Bookings;
using RoomBooking.ConsoleClient.Models;
using RoomBooking.ConsoleClient.Services;
using RoomBooking.Domain.Rooms;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RoomBooking.ConsoleClient.Ui
{
    public sealed class ConsoleMenu
    {
        private readonly BookingService _bookingService;
        private readonly UserDirectory _userDirectory;
        private UserDto? _currentUser;

        public ConsoleMenu(BookingService bookingService, UserDirectory userDirectory)
        {
            _bookingService = bookingService;
            _userDirectory = userDirectory;
        }

        public void Run()
        {
            Console.WriteLine("=== Система бронирования аудиторий ===");
            if (!SelectUser())
                return;

            while (true)
            {
                PrintMenu();
                var choice = ConsoleInput.ReadInt("Выберите действие", 0, 7);
                Console.WriteLine();

                try
                {
                    switch (choice)
                    {
                        case 1:
                            SelectUser();
                            break;
                        case 2:
                            ShowRooms();
                            break;
                        case 3:
                            ShowRoomSchedule();
                            break;
                        case 4:
                            BookSingle();
                            break;
                        case 5:
                            BookSeries();
                            break;
                        case 6:
                            RescheduleBooking();
                            break;
                        case 7:
                            CancelBooking();
                            break;
                        case 0:
                            Console.WriteLine("Выход из программы.");
                            return;
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Внутренняя ошибка приложения: {ex.Message}");
                }

                Console.WriteLine();
            }
        }

        private void PrintMenu()
        {
            Console.WriteLine($"Текущий пользователь: {_currentUser!.Name} [{_currentUser.RoleLabel}]");
            Console.WriteLine("1. Сменить пользователя");
            Console.WriteLine("2. Список аудиторий");
            Console.WriteLine("3. Расписание аудитории на день");
            Console.WriteLine("4. Забронировать аудиторию");
            Console.WriteLine("5. Забронировать серию (на N недель)");
            Console.WriteLine("6. Перенести свою бронь");
            Console.WriteLine("7. Отменить свою бронь");
            Console.WriteLine("0. Выход");
        }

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
                Console.WriteLine($"{i + 1}. {users[i].Name} ({users[i].RoleLabel})");

            var index = ConsoleInput.ReadInt("Номер пользователя", 1, users.Count) - 1;
            _currentUser = users[index];
            Console.WriteLine($"Вы вошли как: {_currentUser.Name} [{_currentUser.RoleLabel}]");
            return true;
        }

        private void ShowRooms()
        {
            var rooms = _bookingService.GetRooms().Select(RoomDto.FromDomain).ToList();
            Console.WriteLine("Доступные аудитории:");
            for (var i = 0; i < rooms.Count; i++)
                Console.WriteLine($"{i + 1}. {rooms[i].Name} (вместимость: {rooms[i].Capacity} чел.)");
        }

        private Room? PickRoom()
        {
            var rooms = _bookingService.GetRooms();
            if (rooms.Count == 0)
            {
                Console.WriteLine("Аудитории не найдены.");
                return null;
            }

            for (var i = 0; i < rooms.Count; i++)
            {
                var dto = RoomDto.FromDomain(rooms[i]);
                Console.WriteLine($"{i + 1}. {dto.Name} (вместимость: {dto.Capacity} чел.)");
            }

            var index = ConsoleInput.ReadInt("Выберите номер аудитории", 1, rooms.Count) - 1;
            return rooms[index];
        }

        private void ShowRoomSchedule()
        {
            var room = PickRoom();
            if (room is null)
                return;

            var date = ConsoleInput.ReadDate("Введите дату");
            PrintBookingsForDay(room, date);
        }

        private void PrintBookingsForDay(Room room, DateOnly date)
        {
            var bookings = room.GetBookingsOn(date)
                .Select(b => BookingDto.FromDomain(b, _currentUser!.Id))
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
                var mark = b.IsMine ? " [МОЯ БРОНЬ]" : string.Empty;
                Console.WriteLine($"  {i + 1}. {b.Start:HH:mm}–{b.End:HH:mm} | {b.OwnerName} ({b.OwnerRoleLabel}){mark}");
            }
        }

        private void BookSingle()
        {
            var room = PickRoom();
            if (room is null)
                return;

            var date = ConsoleInput.ReadDate("Дата бронирования");
            var startTime = ConsoleInput.ReadTime("Время начала");
            var endTime = ConsoleInput.ReadTime("Время окончания");

            var start = date.ToDateTime(startTime);
            var end = date.ToDateTime(endTime);

            var result = _bookingService.Book(room.Id, _currentUser!.Id, start, end);
            if (!result.IsSuccess)
            {
                Console.WriteLine(ErrorFormatter.Format(result.Error!));
                return;
            }

            Console.WriteLine($"Успешно забронировано: {room.Name}, {start:dd.MM.yyyy HH:mm}–{end:HH:mm}.");
        }

        private void BookSeries()
        {
            var room = PickRoom();
            if (room is null)
                return;

            var date = ConsoleInput.ReadDate("Дата первой брони");
            var startTime = ConsoleInput.ReadTime("Время начала");
            var endTime = ConsoleInput.ReadTime("Время окончания");
            var weeks = ConsoleInput.ReadInt("Количество недель", 1, 52);

            var start = date.ToDateTime(startTime);
            var end = date.ToDateTime(endTime);

            var result = _bookingService.BookWeekly(room.Id, _currentUser!.Id, start, end, weeks);
            if (!result.IsSuccess)
            {
                Console.WriteLine(ErrorFormatter.Format(result.Error!));
                return;
            }

            Console.WriteLine($"Серия успешно создана ({result.Created.Count} нед.) для «{room.Name}».");
        }

        private void RescheduleBooking()
        {
            var room = PickRoom();
            if (room is null)
                return;

            var date = ConsoleInput.ReadDate("Дата текущей брони");
            var bookings = room.GetBookingsOn(date);
            if (bookings.Count == 0)
            {
                Console.WriteLine("На эту дату броней нет.");
                return;
            }

            PrintBookingsForDay(room, date);
            var index = ConsoleInput.ReadInt("Выберите номер брони для переноса", 1, bookings.Count) - 1;
            var selected = bookings[index];

            var newDate = ConsoleInput.ReadDate("Новая дата");
            var newStartTime = ConsoleInput.ReadTime("Новое время начала");
            var newEndTime = ConsoleInput.ReadTime("Новое время окончания");

            var result = _bookingService.Reschedule(
                room.Id,
                selected.Id,
                _currentUser!.Id,
                newDate.ToDateTime(newStartTime),
                newDate.ToDateTime(newEndTime));

            if (!result.IsSuccess)
            {
                Console.WriteLine(ErrorFormatter.Format(result.Error!));
                return;
            }

            Console.WriteLine("Бронь успешно перенесена.");
        }

        private void CancelBooking()
        {
            var room = PickRoom();
            if (room is null)
                return;

            var date = ConsoleInput.ReadDate("Дата брони для отмены");
            var bookings = room.GetBookingsOn(date);
            if (bookings.Count == 0)
            {
                Console.WriteLine("На эту дату броней нет.");
                return;
            }

            PrintBookingsForDay(room, date);
            var index = ConsoleInput.ReadInt("Выберите номер брони для отмены", 1, bookings.Count) - 1;
            var selected = bookings[index];

            var result = _bookingService.Cancel(room.Id, selected.Id, _currentUser!.Id);
            if (!result.IsSuccess)
            {
                Console.WriteLine(ErrorFormatter.Format(result.Error!));
                return;
            }

            Console.WriteLine("Бронь успешно отменена.");
        }
    }
}
