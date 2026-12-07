using System.Globalization;

namespace RoomBooking.ConsoleClient.Ui
{
    public static class ConsoleInput
    {
        public static int? ReadInt(string prompt, int min, int max)
        {
            while (true)
            {
                Console.Write($"{prompt} ({min}–{max}): ");
                var raw = Console.ReadLine();
                if (raw is null)
                {
                    Console.WriteLine();
                    return null;
                }

                if (int.TryParse(raw.Trim(), out var value) && value >= min && value <= max)
                    return value;

                Console.WriteLine($"Некорректный ввод. Введите целое число от {min} до {max}.");
            }
        }

        public static DateOnly? ReadDate(string prompt)
        {
            while (true)
            {
                Console.Write($"{prompt} (формат ГГГГ-ММ-ДД, например 2026-12-02): ");
                var raw = Console.ReadLine();
                if (raw is null)
                {
                    Console.WriteLine();
                    return null;
                }

                if (DateOnly.TryParseExact(raw.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                    return date;

                Console.WriteLine("Некорректная дата. Используйте формат ГГГГ-ММ-ДД.");
            }
        }

        public static TimeOnly? ReadTime(string prompt)
        {
            while (true)
            {
                Console.Write($"{prompt} (формат ЧЧ:ММ, например 10:00): ");
                var raw = Console.ReadLine();
                if (raw is null)
                {
                    Console.WriteLine();
                    return null;
                }

                if (TimeOnly.TryParseExact(raw.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
                    return time;

                Console.WriteLine("Некорректное время. Используйте формат ЧЧ:ММ.");
            }
        }
    }
}
