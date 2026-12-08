using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RoomBooking.Application.Abstractions;
using RoomBooking.Application.Bookings;
using RoomBooking.Domain.Rooms;
using RoomBooking.Domain.Rules;

namespace RoomBooking.Infrastructure
{
    public static class DependencyInjection
    {
        public static IServiceCollection AddRoomBooking(
            this IServiceCollection services,
            string connectionString)
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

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
                services.AddDbContext<RoomBookingDbContext>(options =>
                    options.UseSqlite(connectionString));
            }

            services.AddScoped<IRoomRepository, SqliteRoomRepository>();
            services.AddScoped<IUserRepository, SqliteUserRepository>();
            services.TryAddSingleton<IClock, SystemClock>();
            services.TryAddSingleton(_ => BookingPolicy.CreateDefault());
            services.TryAddSingleton<INotificationSender, NoOpNotificationSender>();
            services.AddScoped<BookingService>();

            return services;
        }

        private sealed class NoOpNotificationSender : INotificationSender
        {
            public void NotifyDisplaced(Booking displacedBooking)
            {
            }
        }
    }
}
