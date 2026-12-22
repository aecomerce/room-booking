using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RoomBooking.Application.Abstractions;
using RoomBooking.Application.Notifications;
using RoomBooking.Application.Bookings;
using RoomBooking.ConsoleClient.Logging;
using RoomBooking.ConsoleClient.Notifications;
using RoomBooking.ConsoleClient.Services;
using RoomBooking.ConsoleClient.Ui;
using RoomBooking.Domain.Results;
using RoomBooking.Domain.Rooms;
using RoomBooking.Domain.Users;
using RoomBooking.Infrastructure;
using System.Diagnostics;
using System.Text;

namespace RoomBooking.ConsoleClient.Tests;

[TestFixture]
public class EndToEndBookingTests
{
    private static readonly Guid StudentId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid TeacherId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid RoomId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly DateTime SlotStart = new(2026, 12, 2, 5, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime SlotEnd = new(2026, 12, 2, 7, 0, 0, DateTimeKind.Utc);

    [Test]
    public void TeacherDisplacesStudentBooking_AndStudentReceivesNotification()
    {
        using var provider = BuildTestProvider(SlotStart.AddDays(-1));

        var originalOut = Console.Out;
        using var consoleOutput = new StringWriter();
        Console.SetOut(consoleOutput);

        try
        {
            using (var studentScope = provider.CreateScope())
            {
                var service = studentScope.ServiceProvider.GetRequiredService<BookingService>();
                var studentResult = service.Book(RoomId, StudentId, SlotStart, SlotEnd);

                Assert.That(studentResult.IsSuccess, Is.True);
                Assert.That(studentResult.Created, Has.Count.EqualTo(1));
                Assert.That(studentResult.Displaced, Is.Empty);
            }

            using (var teacherScope = provider.CreateScope())
            {
                var service = teacherScope.ServiceProvider.GetRequiredService<BookingService>();
                var teacherResult = service.Book(RoomId, TeacherId, SlotStart, SlotEnd);

                Assert.That(teacherResult.IsSuccess, Is.True);
                Assert.That(teacherResult.Created, Has.Count.EqualTo(1));
                Assert.That(teacherResult.Displaced, Has.Count.EqualTo(1));
                Assert.That(teacherResult.Displaced[0].Owner.Id, Is.EqualTo(StudentId));
            }

            var outputText = consoleOutput.ToString();
            Assert.That(outputText, Does.Contain("УВЕДОМЛЕНИЕ О ВЫТЕСНЕНИИ БРОНИ"));
            Assert.That(outputText, Does.Contain("Студент"));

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

    [TestCase("")]
    [TestCase("1\n")]
    [TestCase("1\n4\n1\n2026-12-02\n")]
    public void ConsoleMenu_ExitsGracefullyOnEof_WithoutInfiniteLoop(string input)
    {
        using var provider = BuildTestProvider(SlotStart.AddDays(-1));

        var originalIn = Console.In;
        var originalOut = Console.Out;
        using var reader = new StringReader(input.Replace("\n", Environment.NewLine));
        using var writer = new StringWriter();
        Console.SetIn(reader);
        Console.SetOut(writer);

        try
        {
            using var scope = provider.CreateScope();
            var menu = scope.ServiceProvider.GetRequiredService<ConsoleMenu>();
            menu.Run();

            Assert.That(writer.ToString(), Does.Contain("Выход из программы."));
        }
        finally
        {
            Console.SetIn(originalIn);
            Console.SetOut(originalOut);
        }
    }

    [Test]
    public void ConsoleMenu_HidesExceptionDetailsFromTerminal_AndWritesToLogFile()
    {
        var tempLogPath = Path.Combine(Path.GetTempPath(), $"rb-menu-err-{Guid.NewGuid():N}.log");

        try
        {
            var services = new ServiceCollection();
            services.AddRoomBooking("Data Source=:memory:");
            services.Replace(ServiceDescriptor.Scoped<IRoomRepository, ThrowingRoomRepository>());
            services.AddSingleton(new FileErrorLogger(tempLogPath));
            services.AddScoped<UserDirectory>();
            services.AddScoped<ConsoleMenu>();

            using var provider = services.BuildServiceProvider();
            using (var initScope = provider.CreateScope())
            {
                var db = initScope.ServiceProvider.GetRequiredService<RoomBookingDbContext>();
                db.Database.EnsureCreated();
            }

            var userInput = string.Join(Environment.NewLine, ["1", "2", "0"]) + Environment.NewLine;

            var originalIn = Console.In;
            var originalOut = Console.Out;
            var originalErr = Console.Error;
            using var reader = new StringReader(userInput);
            using var userOutput = new StringWriter();
            using var errOutput = new StringWriter();
            Console.SetIn(reader);
            Console.SetOut(userOutput);
            Console.SetError(errOutput);

            try
            {
                using var scope = provider.CreateScope();
                var menu = scope.ServiceProvider.GetRequiredService<ConsoleMenu>();
                menu.Run();

                var displayed = userOutput.ToString();
                var stdErr = errOutput.ToString();

                Assert.That(displayed, Does.Contain("Произошла внутренняя ошибка при выполнении операции."));
                Assert.That(displayed, Does.Not.Contain("Secret database failure details"));
                Assert.That(displayed, Does.Not.Contain("ThrowingRoomRepository"));
                Assert.That(stdErr, Is.Empty);
            }
            finally
            {
                Console.SetIn(originalIn);
                Console.SetOut(originalOut);
                Console.SetError(originalErr);
            }

            Assert.That(File.Exists(tempLogPath), Is.True);
            var logContent = File.ReadAllText(tempLogPath, Encoding.UTF8);
            Assert.That(logContent, Does.Contain("Secret database failure details"));
            Assert.That(logContent, Does.Contain("ThrowingRoomRepository"));
        }
        finally
        {
            if (File.Exists(tempLogPath))
                File.Delete(tempLogPath);
        }
    }

    [Test]
    public void RealConsoleProcess_OnStartupError_PrintsUtf8FriendlyMessage_ExitsWithCode1_AndLogsDetails()
    {
        var tempLogPath = Path.Combine(Path.GetTempPath(), $"rb-startup-err-{Guid.NewGuid():N}.log");
        var clientDllPath = typeof(ConsoleMenu).Assembly.Location;

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "dotnet",
                Arguments = $"\"{clientDllPath}\"",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            startInfo.Environment["ROOMBOOKING_CONNECTION_STRING"] = "InvalidConnectionOption=BrokenValue";
            startInfo.Environment["ROOMBOOKING_ERROR_LOG"] = tempLogPath;

            using var process = Process.Start(startInfo)!;
            var stdout = process.StandardOutput.ReadToEnd();
            var stderr = process.StandardError.ReadToEnd();
            process.WaitForExit(15000);

            Assert.That(process.ExitCode, Is.EqualTo(1));
            Assert.That(stdout, Does.Contain("Не удалось запустить приложение из-за внутренней ошибки."));
            Assert.That(stdout, Does.Not.Contain("ArgumentException"));
            Assert.That(stdout, Does.Not.Contain("InvalidConnectionOption"));
            Assert.That(stderr, Is.Empty);

            Assert.That(File.Exists(tempLogPath), Is.True);
            var logContent = File.ReadAllText(tempLogPath, Encoding.UTF8);
            Assert.That(logContent, Does.Contain("invalidconnectionoption"));
        }
        finally
        {
            if (File.Exists(tempLogPath))
                File.Delete(tempLogPath);
        }
    }

    [Test]
    public void OutsideWorkingHours_ReturnsLocalizedRussianMessage()
    {
        using var provider = BuildTestProvider(SlotStart.AddDays(-1));
        using var scope = provider.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<BookingService>();

        var earlyStart = new DateTime(2026, 12, 2, 2, 0, 0, DateTimeKind.Utc);
        var earlyEnd = new DateTime(2026, 12, 2, 4, 0, 0, DateTimeKind.Utc);

        var result = service.Book(RoomId, StudentId, earlyStart, earlyEnd);

        Assert.That(result.IsSuccess, Is.False);
        Assert.That(result.Error!.Code, Is.EqualTo(BookingErrorCode.OutsideWorkingHours));

        var formatted = ErrorFormatter.Format(result.Error);
        Assert.That(formatted, Does.Contain("рабочие часы"));
        Assert.That(formatted, Does.Contain("08:00"));
        Assert.That(formatted, Does.Contain("22:00"));
    }

    private static ServiceProvider BuildTestProvider(DateTime currentTime)
    {
        var tempLogPath = Path.Combine(Path.GetTempPath(), $"rb-test-{Guid.NewGuid():N}.log");
        var services = new ServiceCollection();
        services.AddRoomBooking("Data Source=:memory:");
        services.Replace(ServiceDescriptor.Singleton<IClock>(new FixedClock(currentTime)));
        services.Replace(ServiceDescriptor.Singleton<INotificationSender, ConsoleNotificationSender>());
        services.AddSingleton(new FileErrorLogger(tempLogPath));
        services.AddScoped<UserDirectory>();
        services.AddScoped<ConsoleMenu>();

        var provider = services.BuildServiceProvider();
        using var initScope = provider.CreateScope();
        var db = initScope.ServiceProvider.GetRequiredService<RoomBookingDbContext>();
        db.Database.EnsureCreated();

        return provider;
    }

    private sealed class FixedClock(DateTime now) : IClock
    {
        public DateTime UtcNow => now;
    }

    private sealed class ThrowingRoomRepository : IRoomRepository
    {
        public Room? FindById(Guid roomId) =>
            throw new InvalidOperationException("Secret database failure details");

        public IReadOnlyList<Room> GetAll() =>
            throw new InvalidOperationException("Secret database failure details");

        public IReadOnlyList<ActiveBooking> GetActiveBookings(Guid userId, DateTime utcNow) =>
            throw new InvalidOperationException("Secret database failure details");

        public void Save(Room room) =>
            throw new InvalidOperationException("Secret database failure details");

        public void Save(Room room, IReadOnlyList<DisplacementNotification> notifications) => Save(room);
    }
}
