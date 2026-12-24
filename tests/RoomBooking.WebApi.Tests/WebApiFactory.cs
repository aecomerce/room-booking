using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RoomBooking.Application.Abstractions;
using RoomBooking.Domain.Scheduling;
using RoomBooking.Infrastructure;

namespace RoomBooking.WebApi.Tests;

/// <summary>
/// Тестовый хост: подменяет зависимости BookingService на in-memory-фейки
/// с фиксированными часами и известными пользователями. Хранилище в тестах - SQLite
/// в памяти (переопределяем DbContext, зарегистрированный в AddRoomBooking),
/// чтобы не создавать файл на диске.
/// </summary>
internal sealed class WebApiFactory(UniversityCalendar? calendar = null) : WebApplicationFactory<Program>
{
    public DateTime Now { get; } = new(2026, 12, 1, 4, 0, 0, DateTimeKind.Utc);

    public InMemoryRoomRepository Rooms { get; } = new();
    public InMemoryUserRepository Users { get; } = new();
    public RecordingNotificationSender Notifications { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureServices(services =>
        {
            // AddRoomBooking регистрирует файловый DbContext; в тестах заменяем его на SQLite в памяти.
            services.RemoveAll<RoomBookingDbContext>();
            services.RemoveAll<DbContextOptions<RoomBookingDbContext>>();

            services.AddSingleton<SqliteConnection>(_ =>
            {
                var connection = new SqliteConnection("Data Source=:memory:");
                connection.Open();
                return connection;
            });

            services.AddDbContext<RoomBookingDbContext>((sp, options) =>
                options.UseSqlite(sp.GetRequiredService<SqliteConnection>()));

            services.AddSingleton<IRoomRepository>(Rooms);
            services.AddSingleton<IUserRepository>(Users);
            if (calendar is not null)
                services.AddSingleton(calendar);

            services.AddSingleton<IClock>(new FixedClock(Now));
            services.AddSingleton<INotificationSender>(Notifications);
        });
    }
}
