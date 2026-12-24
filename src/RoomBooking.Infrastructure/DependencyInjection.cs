using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RoomBooking.Application.Abstractions;
using RoomBooking.Application.Bookings;
using RoomBooking.Application.Notifications;
using RoomBooking.Domain.Rules;
using RoomBooking.Domain.Scheduling;

namespace RoomBooking.Infrastructure
{
    public static class DependencyInjection
    {
        public const string DefaultConnectionString = "Data Source=roombooking-utc.db";
        public const string TimeZoneConfigurationKey = "University:TimeZoneId";
        public const string DefaultTimeZoneId = "Asia/Yekaterinburg";

        public static IServiceCollection AddRoomBooking(
            this IServiceCollection services,
            string connectionString,
            string? universityTimeZoneId = null)
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

            var zoneId = universityTimeZoneId ?? DefaultTimeZoneId;
            if (!TimeZoneInfo.TryFindSystemTimeZoneById(zoneId, out var zone) || !zone.HasIanaId)
                throw new ArgumentException($"Invalid university IANA time zone: {zoneId}", nameof(universityTimeZoneId));

            services.AddSingleton(new UniversityCalendar(zone));
            var builder = new SqliteConnectionStringBuilder(connectionString);
            if (builder.Mode == SqliteOpenMode.Memory || builder.DataSource == ":memory:")
            {
                services.AddSingleton(_ =>
                {
                    var connection = new SqliteConnection(connectionString);
                    connection.Open();
                    return connection;
                });

                services.AddDbContext<RoomBookingDbContext>((sp, options) =>
                    options.UseSqlite(sp.GetRequiredService<SqliteConnection>()));
            }
            else
            {
                if (!builder.ShouldSerialize("Default Timeout"))
                    builder.DefaultTimeout = 1;
                services.AddDbContext<RoomBookingDbContext>(options =>
                    options.UseSqlite(builder.ConnectionString));
            }

            services.AddScoped<IRoomRepository, SqliteRoomRepository>();
            services.AddScoped<IUserRepository, SqliteUserRepository>();
            services.AddScoped<INotificationReader, SqliteNotificationReader>();
            services.TryAddSingleton<IClock, SystemClock>();
            services.TryAddSingleton(sp => BookingPolicy.CreateDefault(sp.GetRequiredService<UniversityCalendar>()));
            services.AddScoped(sp => new BookingService(
                sp.GetRequiredService<IRoomRepository>(), sp.GetRequiredService<IUserRepository>(),
                sp.GetRequiredService<IClock>(), sp.GetService<INotificationSender>(),
                sp.GetRequiredService<BookingPolicy>(), sp.GetRequiredService<UniversityCalendar>()));

            return services;
        }
    }
}
