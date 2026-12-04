using RoomBooking.Domain.Results;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RoomBooking.ConsoleClient.Ui
{
    public static class ErrorFormatter
    {
        public static string Format(BookingError error) =>
            error.Code switch
            {
                BookingErrorCode.InvalidTimeRange => "Ошибка: время окончания должно быть позже времени начала.",
                BookingErrorCode.InPast => "Ошибка: нельзя забронировать или перенести на время, которое уже прошло.",
                BookingErrorCode.TooLong => "Ошибка: превышена максимальная длительность брони (не более 3 часов).",
                BookingErrorCode.WeekendNotAllowed => "Ошибка: студенты не могут бронировать аудитории на субботу и воскресенье.",
                BookingErrorCode.Overlap => "Ошибка: выбранное время уже занято бронью, которую нельзя вытеснить.",
                BookingErrorCode.BookingNotFound => "Ошибка: указанная бронь не найдена.",
                BookingErrorCode.NotOwner => "Ошибка: изменять или отменять можно только свои брони.",
                BookingErrorCode.RoomNotFound => "Ошибка: выбранная аудитория не найдена.",
                BookingErrorCode.UserNotFound => "Ошибка: пользователь не найден.",
                _ => $"Отказ операции: {error.Message}"
            };
    }
}
