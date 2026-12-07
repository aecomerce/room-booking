using Microsoft.Extensions.DependencyInjection;
using RoomBooking.Application.Abstractions;
using RoomBooking.Application.Bookings;
using RoomBooking.ConsoleClient.Notifications;
using RoomBooking.ConsoleClient.Services;
using RoomBooking.ConsoleClient.Ui;
using RoomBooking.Infrastructure;

try
{
    var services = new ServiceCollection();

    services.AddRoomBooking("Data Source=roombooking.db");
    services.AddSingleton<INotificationSender, ConsoleNotificationSender>();
    services.AddScoped<UserDirectory>();
    services.AddScoped(sp => new ConsoleMenu(
        sp.GetRequiredService<BookingService>(),
        sp.GetRequiredService<UserDirectory>(),
        Console.Error));

    using var provider = services.BuildServiceProvider();
    using (var initScope = provider.CreateScope())
    {
        var db = initScope.ServiceProvider.GetRequiredService<RoomBookingDbContext>();
        db.Database.EnsureCreated();
    }

    using var scope = provider.CreateScope();
    var menu = scope.ServiceProvider.GetRequiredService<ConsoleMenu>();
    menu.Run();
}
catch (Exception ex)
{
    Console.Error.WriteLine($"[{DateTime.Now:O}] Критическая ошибка при запуске приложения: {ex}");
    Console.WriteLine("Не удалось запустить приложение из-за внутренней ошибки. Проверьте конфигурацию и повторите попытку.");
    Environment.ExitCode = 1;
}