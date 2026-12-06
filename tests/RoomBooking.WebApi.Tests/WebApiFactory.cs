using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Primitives;
using RoomBooking.Application.Abstractions;

namespace RoomBooking.WebApi.Tests;

/// <summary>
/// Тестовый хост: подменяет зависимости BookingService на in-memory-фейки
/// с фиксированными часами и известными пользователями. База в тестах - SQLite
/// в памяти, чтобы не создавать файл на диске.
/// </summary>
internal sealed class WebApiFactory : WebApplicationFactory<Program>
{
    public DateTime Now { get; } = new(2026, 12, 1, 9, 0, 0);

    public InMemoryRoomRepository Rooms { get; } = new();
    public InMemoryUserRepository Users { get; } = new();
    public RecordingNotificationSender Notifications { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.Add(new InMemoryConfigSource(new Dictionary<string, string?>
            {
                ["ConnectionStrings:RoomBooking"] = "Data Source=:memory:"
            }));
        });

        builder.ConfigureServices(services =>
        {
            services.AddSingleton<IRoomRepository>(Rooms);
            services.AddSingleton<IUserRepository>(Users);
            services.AddSingleton<IClock>(new FixedClock(Now));
            services.AddSingleton<INotificationSender>(Notifications);
        });
    }

    private sealed class InMemoryConfigSource : IConfigurationSource
    {
        private readonly IReadOnlyDictionary<string, string?> _data;

        public InMemoryConfigSource(IReadOnlyDictionary<string, string?> data) => _data = data;

        public IConfigurationProvider Build(IConfigurationBuilder builder) =>
            new InMemoryConfigProvider(_data);
    }

    private sealed class InMemoryConfigProvider : IConfigurationProvider
    {
        private readonly IReadOnlyDictionary<string, string?> _data;

        public InMemoryConfigProvider(IReadOnlyDictionary<string, string?> data) => _data = data;

        public bool TryGet(string key, out string? value) => _data.TryGetValue(key, out value);

        public void Set(string key, string? value) { }

        public IChangeToken GetReloadToken() => NullChangeToken.Singleton;

        public void Load() { }

        public IEnumerable<string> GetChildKeys(IEnumerable<string> earlierKeys, string? parentPath) =>
            Enumerable.Empty<string>();
    }
}
