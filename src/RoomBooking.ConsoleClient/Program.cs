using Microsoft.Extensions.DependencyInjection;
using RoomBooking.Application.Abstractions;
using RoomBooking.Application.Bookings;
using RoomBooking.ConsoleClient.Logging;
using RoomBooking.ConsoleClient.Notifications;
using RoomBooking.ConsoleClient.Services;
using RoomBooking.ConsoleClient.Ui;
using RoomBooking.Infrastructure;
using System.Text;

Console.InputEncoding = Encoding.UTF8;
Console.OutputEncoding = Encoding.UTF8;

var connectionString = Environment.GetEnvironmentVariable("ROOMBOOKING_CONNECTION_STRING")
    ?? DependencyInjection.DefaultConnectionString;
var errorLogPath = Environment.GetEnvironmentVariable("ROOMBOOKING_ERROR_LOG")
    ?? "roombooking-errors.log";

var errorLogger = new FileErrorLogger(errorLogPath);

try
{
    var services = new ServiceCollection();

    services.AddRoomBooking(connectionString,
        Environment.GetEnvironmentVariable(DependencyInjection.TimeZoneConfigurationKey.Replace(":", "__"))
        ?? Environment.GetEnvironmentVariable(DependencyInjection.TimeZoneConfigurationKey));
    services.AddSingleton<INotificationSender, ConsoleNotificationSender>();
    services.AddSingleton(errorLogger);
    services.AddScoped<UserDirectory>();
    services.AddScoped<ConsoleMenu>();

    using var provider = services.BuildServiceProvider();
    using (var initScope = provider.CreateScope())
    {
        var db = initScope.ServiceProvider.GetRequiredService<RoomBookingDbContext>();
        db.InitializeUtcStorage();
    }

    using var scope = provider.CreateScope();
    var menu = scope.ServiceProvider.GetRequiredService<ConsoleMenu>();
    menu.Run();
}
catch (Exception ex)
{
    errorLogger.Log("Критическая ошибка при запуске приложения", ex);
    Console.WriteLine("Не удалось запустить приложение из-за внутренней ошибки. Проверьте настройки подключения и повторите попытку.");
    Environment.ExitCode = 1;
}