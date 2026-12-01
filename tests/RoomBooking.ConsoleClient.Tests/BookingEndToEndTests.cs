using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RoomBooking.Application.Abstractions;
using RoomBooking.Application.Bookings;
using RoomBooking.ConsoleClient.Notifications;
using RoomBooking.Domain.Users;
using RoomBooking.Infrastructure;

namespace RoomBooking.ConsoleClient.Tests;

[TestFixture]
public class EndToEndBookingTests
{
    private static readonly Guid StudentId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid TeacherId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid RoomId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly DateTime SlotStart = new(2026, 12, 2, 10, 0, 0);
    private static readonly DateTime SlotEnd = new(2026, 12, 2, 12, 0, 0);

    [Test]
    public void TeacherDisplacesStudentBooking_AndStudentReceivesNotification()
    {
        var services = new ServiceCollection();
        services.AddRoomBooking("Data Source=:memory:");

        // Подменяем часы для детерминированности теста и подключаем ConsoleNotificationSender
        services.Replace(ServiceDescriptor.Singleton<IClock>(new FixedClock(SlotStart.AddDays(-1))));
        services.Replace(ServiceDescriptor.Singleton<INotificationSender, ConsoleNotificationSender>());

        using var provider = services.BuildServiceProvider();

        // Инициализируем схему БД и seed-данные в памяти
        using (var initScope = provider.CreateScope())
        {
            var db = initScope.ServiceProvider.GetRequiredService<RoomBookingDbContext>();
            db.Database.EnsureCreated();
        }

        // Перехватываем вывод консоли, чтобы проверить уведомление ConsoleNotificationSender
        var originalOut = Console.Out;
        using var consoleOutput = new StringWriter();
        Console.SetOut(consoleOutput);

        try
        {
            // 1. Студент бронирует аудиторию
            using (var studentScope = provider.CreateScope())
            {
                var service = studentScope.ServiceProvider.GetRequiredService<BookingService>();
                var studentResult = service.Book(RoomId, StudentId, SlotStart, SlotEnd);

                Assert.That(studentResult.IsSuccess, Is.True);
                Assert.That(studentResult.Created, Has.Count.EqualTo(1));
                Assert.That(studentResult.Displaced, Is.Empty);
            }

            // 2. Преподаватель бронирует пересекающийся слот -> вытесняет студента
            using (var teacherScope = provider.CreateScope())
            {
                var service = teacherScope.ServiceProvider.GetRequiredService<BookingService>();
                var teacherResult = service.Book(RoomId, TeacherId, SlotStart, SlotEnd);

                Assert.That(teacherResult.IsSuccess, Is.True);
                Assert.That(teacherResult.Created, Has.Count.EqualTo(1));
                Assert.That(teacherResult.Displaced, Has.Count.EqualTo(1));
                Assert.That(teacherResult.Displaced[0].Owner.Id, Is.EqualTo(StudentId));
            }

            // 3. Проверяем, что студент получил уведомление в консоль
            var outputText = consoleOutput.ToString();
            Assert.That(outputText, Does.Contain("УВЕДОМЛЕНИЕ О ВЫТЕСНЕНИИ БРОНИ"));
            Assert.That(outputText, Does.Contain("Студент"));

            // 4. Проверяем состояние в БД: осталась только бронь преподавателя
            using (var verifyScope = provider.CreateScope())
            {
                var rooms = verifyScope.ServiceProvider.GetRequiredService<IRoomRepository>();
                var room = rooms.FindById(RoomId)!;

                Assert.That(room.Bookings, Has.Count.EqualTo(1));
                Assert.That(room.Bookings[0].Owner.Role, Is.EqualTo(UserRole.Teacher));
                Assert.That(room.Bookings[0].Owner.Id, Is.EqualTo(TeacherId));
            }
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    private sealed class FixedClock(DateTime now) : IClock
    {
        public DateTime Now => now;
    }
}
