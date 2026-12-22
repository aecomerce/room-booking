using RoomBooking.Domain.Results;

namespace RoomBooking.ConsoleClient.Ui
{
    public static class ErrorFormatter
    {
        public static string Format(BookingError error) =>
            error.Code switch
            {
                BookingErrorCode.InvalidTimeRange => "Ошибка: время окончания должно быть позже времени начала.",
                BookingErrorCode.InvalidWeeks => "Ошибка: серия выходит за допустимый диапазон дат.",
                BookingErrorCode.InvalidLocalTime => "Ошибка: один из интервалов серии содержит неоднозначное или несуществующее местное время.",
                BookingErrorCode.InPast => "Ошибка: нельзя забронировать или перенести на время, которое уже прошло.",
                BookingErrorCode.TooLong => "Ошибка: превышена максимальная длительность брони (не более 3 часов).",
                BookingErrorCode.WeekendNotAllowed => "Ошибка: студенты не могут бронировать аудитории на субботу и воскресенье.",
                BookingErrorCode.OutsideWorkingHours => "Ошибка: бронирование возможно только в рабочие часы (с 08:00 до 22:00 в пределах одного дня).",
                BookingErrorCode.Overlap => "Ошибка: выбранное время уже занято бронью, которую нельзя вытеснить.",
                BookingErrorCode.BookingStorageBusy => "Хранилище бронирований временно занято. Повторите операцию.",
                BookingErrorCode.BookingNotFound => "Ошибка: указанная бронь не найдена.",
                BookingErrorCode.NotOwner => "Ошибка: изменять или отменять можно только свои брони.",
                BookingErrorCode.RoomNotFound => "Ошибка: выбранная аудитория не найдена.",
                BookingErrorCode.UserNotFound => "Ошибка: пользователь не найден.",
                _ => "Ошибка: операция отклонена из-за нарушения правил бронирования."
            };
    }
}
