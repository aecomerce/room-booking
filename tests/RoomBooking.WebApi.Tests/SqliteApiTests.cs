using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RoomBooking.Application.Abstractions;
using RoomBooking.Application.Bookings;
using RoomBooking.Application.Notifications;
using RoomBooking.Domain.Rooms;
using RoomBooking.Domain.Scheduling;
using RoomBooking.Infrastructure;

namespace RoomBooking.WebApi.Tests;

[TestFixture]
public sealed class SqliteApiTests
{
    private static readonly Guid RoomId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid OtherRoom = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid Student = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Teacher = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly DateTime Now = new(2026, 12, 1, 4, 0, 0, DateTimeKind.Utc);
    private const string Slot = """{"start":"2026-12-02T10:00+05:00","end":"2026-12-02T11:00+05:00"}""";
    private static readonly string BookingPath = $"/rooms/{RoomId}/bookings";

    private DirectoryInfo _directory = null!;
    private string _connectionString = null!;
    private WebApplicationFactory<Program>? _factory;
    private HttpClient _client = null!;

    [SetUp]
    public void SetUp()
    {
        _directory = Directory.CreateTempSubdirectory("room-mvp04-test-");
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(_directory.FullName, "api.db"),
            Pooling = false,
            DefaultTimeout = 1
        }.ConnectionString;
    }

    [TearDown]
    public void DeleteFixture()
    {
        _client?.Dispose();
        _factory?.Dispose();
        _directory.Delete(recursive: true);
    }

    [Test]
    public async Task Catalogs_AreOrderedAndReturnPublicFields()
    {
        StartHost();
        var users = (await Get("/users")).EnumerateArray().ToArray();
        Assert.That(users.Select(user => user.GetProperty("id").GetGuid()), Is.EqualTo(new[] { Teacher, Student }));
        Assert.That(users.Select(user => user.GetProperty("role").GetString()), Is.EqualTo(new[] { "Teacher", "Student" }));
        Assert.That(users[0].EnumerateObject().Select(p => p.Name), Is.EquivalentTo(new[] { "id", "name", "role" }));

        var rooms = (await Get("/rooms")).EnumerateArray().ToArray();
        Assert.That(rooms.Select(room => room.GetProperty("name").GetString()), Is.EqualTo(new[] { "Переговорка 1", "Переговорка 2", "Р-301", "Р-302" }));
        Assert.That(rooms[0].EnumerateObject().Select(p => p.Name), Is.EquivalentTo(new[] { "id", "name", "capacity" }));
    }

    [Test]
    public async Task Workflow_ResolvesLocationAndReadsCommittedDisplacementAfterRestart()
    {
        StartHost();
        using var created = await Send(HttpMethod.Post, BookingPath, Student, Slot);
        var studentBooking = (await Read(created, 201))[0];
        var location = created.Headers.Location!.ToString();
        var id = studentBooking.GetProperty("id").GetGuid();
        Assert.That(location, Is.EqualTo($"/rooms/{RoomId}/bookings/{id}"));
        var stored = await Get(location);
        Assert.That(stored.GetProperty("id").GetGuid(), Is.EqualTo(id));
        Assert.That(stored.GetProperty("start").GetString(), Is.EqualTo("2026-12-02T05:00:00Z"));
        await AssertError(HttpMethod.Get, $"/rooms/{OtherRoom}/bookings/{id}", 404, "BookingNotFound");
        await AssertError(HttpMethod.Get, $"/rooms/{Guid.NewGuid()}/bookings/{id}", 404, "RoomNotFound");
        var own = (await Get("/bookings", Student))[0];
        Assert.That(own.GetProperty("id").GetGuid(), Is.EqualTo(id));
        Assert.That(own.GetProperty("roomName").GetString(), Is.EqualTo("Р-301"));
        Assert.That((await Get("/bookings", Teacher)).GetArrayLength(), Is.Zero);

        const string movedSlot = """{"start":"2026-12-02T11:00+05:00","end":"2026-12-02T12:00+05:00"}""";
        using var moved = await Send(HttpMethod.Put, location, Student, movedSlot);
        Assert.That((await Read(moved, 200)).GetProperty("id").GetGuid(), Is.EqualTo(id));
        var during = await Get($"/rooms/{RoomId}/schedule?date=2026-12-02");
        Assert.That(during.GetProperty("freeSlots").EnumerateArray().Select(slot => slot.GetProperty("end").GetString()),
            Is.EqualTo(new[] { "2026-12-02T06:00:00Z", "2026-12-02T19:00:00Z" }));

        using var teacherBooking = await Send(HttpMethod.Post, BookingPath, Teacher, movedSlot);
        var teacherId = (await Read(teacherBooking, 201))[0].GetProperty("id").GetGuid();
        await AssertError(HttpMethod.Get, location, 404, "BookingNotFound");
        Assert.That((await Get("/bookings", Student)).GetArrayLength(), Is.Zero);
        Assert.That((await Get("/notifications", Teacher)).GetArrayLength(), Is.Zero);
        var notice = (await Get("/notifications", Student))[0];
        Assert.That(notice.GetProperty("displacedBookingId").GetGuid(), Is.EqualTo(id));
        Assert.That(notice.GetProperty("roomId").GetGuid(), Is.EqualTo(RoomId));
        Assert.That(notice.GetProperty("roomName").GetString(), Is.EqualTo("Р-301"));
        Assert.That(notice.GetProperty("reason").GetString(), Is.EqualTo("DisplacedByHigherPriority"));
        Assert.That(notice.GetProperty("start").GetString(), Is.EqualTo("2026-12-02T06:00:00Z"));
        Assert.That(notice.GetProperty("end").GetString(), Is.EqualTo("2026-12-02T07:00:00Z"));
        Assert.That(notice.GetProperty("createdAt").GetString(), Is.EqualTo("2026-12-01T04:00:00Z"));
        Assert.That(notice.EnumerateObject().Select(p => p.Name), Is.EquivalentTo(
            new[] { "id", "displacedBookingId", "roomId", "roomName", "reason", "start", "end", "createdAt" }));

        StartHost();
        var afterRestart = (await Get("/notifications", Student))[0];
        Assert.That(afterRestart.GetProperty("id").GetGuid(), Is.EqualTo(notice.GetProperty("id").GetGuid()));
        Assert.That((await Get("/bookings", Teacher))[0].GetProperty("id").GetGuid(), Is.EqualTo(teacherId));
        await AssertError(HttpMethod.Delete, teacherBooking.Headers.Location!.ToString(), 403, "NotOwner", Student);
        using var cancelled = await Send(HttpMethod.Delete, teacherBooking.Headers.Location!.ToString(), Teacher);
        Assert.That((int)cancelled.StatusCode, Is.EqualTo(204));
        var after = await Get($"/rooms/{RoomId}/schedule?date=2026-12-02");
        Assert.That(after.GetProperty("bookings").GetArrayLength(), Is.Zero);
        Assert.That(after.GetProperty("freeSlots").GetArrayLength(), Is.EqualTo(1));
    }

    [TestCase("2027-03-14", "2027-03-14T05:00:00Z", "2027-03-15T04:00:00Z")]
    [TestCase("2027-11-07", "2027-11-07T04:00:00Z", "2027-11-08T05:00:00Z")]
    public async Task Schedule_CoversFullUniversityDayAcrossDst(string day, string start, string end)
    {
        StartHost(calendar: new UniversityCalendar(TimeZoneInfo.FindSystemTimeZoneById("America/New_York")));
        var schedule = await Get($"/rooms/{RoomId}/schedule?date={day}");
        var slot = schedule.GetProperty("freeSlots").EnumerateArray().Single();
        Assert.That(slot.GetProperty("start").GetString(), Is.EqualTo(start));
        Assert.That(slot.GetProperty("end").GetString(), Is.EqualTo(end));
        var current = await Get($"/rooms/{RoomId}/schedule");
        Assert.That(current.GetProperty("date").GetString(), Is.EqualTo("2026-11-30"));
    }

    [Test]
    public async Task Schedule_DefaultsToUniversityDateAndClipsLegacyOvernightBookings()
    {
        StartHost();
        var defaultDay = await Get($"/rooms/{RoomId}/schedule");
        Assert.That(defaultDay.GetProperty("date").GetString(), Is.EqualTo("2026-12-01"));

        var midnight = new DateTime(2026, 12, 2, 19, 0, 0, DateTimeKind.Utc);
        SaveFixture(RoomId, (Guid.NewGuid(), Student, midnight.AddHours(-1), midnight.AddHours(1)));
        var first = (await Get($"/rooms/{RoomId}/schedule?date=2026-12-02")).GetProperty("freeSlots").EnumerateArray().Single();
        var second = (await Get($"/rooms/{RoomId}/schedule?date=2026-12-03")).GetProperty("freeSlots").EnumerateArray().Single();
        Assert.That(first.GetProperty("end").GetString(), Is.EqualTo("2026-12-02T18:00:00Z"));
        Assert.That(second.GetProperty("start").GetString(), Is.EqualTo("2026-12-02T20:00:00Z"));
    }

    [Test]
    public async Task ActiveBookings_ExcludeExpiredAndForeignRowsAndUseStableOrdering()
    {
        StartHost();
        var running = Guid.Parse("00000000-0000-0000-0000-000000000005");
        var firstTie = Guid.Parse("00000000-0000-0000-0000-000000000010");
        var secondTie = Guid.Parse("00000000-0000-0000-0000-000000000020");
        SaveFixture(RoomId,
            (Guid.NewGuid(), Student, Now.AddHours(-2), Now),
            (running, Student, Now, Now.AddHours(1)),
            (secondTie, Student, Now.AddHours(2), Now.AddHours(3)));
        SaveFixture(OtherRoom,
            (Guid.NewGuid(), Teacher, Now, Now.AddHours(1)),
            (firstTie, Student, Now.AddHours(2), Now.AddHours(3)));

        var active = (await Get("/bookings", Student)).EnumerateArray();
        Assert.That(active.Select(booking => booking.GetProperty("id").GetGuid()), Is.EqualTo(new[] { running, firstTie, secondTie }));
    }

    [Test]
    public async Task Notifications_AreNewestFirstWithIdAsTieBreaker()
    {
        StartHost();
        using var scope = _factory!.Services.CreateScope();
        var rooms = scope.ServiceProvider.GetRequiredService<IRoomRepository>();
        var room = rooms.FindById(RoomId)!;
        var oldest = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var firstTie = Guid.Parse("00000000-0000-0000-0000-000000000010");
        var lastTie = Guid.Parse("00000000-0000-0000-0000-000000000020");
        rooms.Save(room, [Create(oldest, Now), Create(lastTie, Now.AddHours(1)), Create(firstTie, Now.AddHours(1))]);

        var notices = (await Get("/notifications", Student)).EnumerateArray();
        Assert.That(notices.Select(notice => notice.GetProperty("id").GetGuid()),
            Is.EqualTo(new[] { firstTie, lastTie, oldest }));

        DisplacementNotification Create(Guid id, DateTime created) =>
            new(id, Student, Guid.NewGuid(), RoomId, room.Name, Now, Now.AddHours(1), "DisplacedByHigherPriority", created);
    }

    [Test]
    public async Task Series_ReturnsFirstLocationAndRejectsOverflowWithoutPartialWrites()
    {
        StartHost();
        using var series = await Send(HttpMethod.Post, BookingPath, Teacher, Slot[..^1] + ",\"weeks\":52}");
        var created = await Read(series, 201);
        Assert.That(created.GetArrayLength(), Is.EqualTo(52));
        var first = await Get(series.Headers.Location!.ToString());
        Assert.That(first.GetProperty("id").GetGuid(), Is.EqualTo(created[0].GetProperty("id").GetGuid()));
        await AssertError(HttpMethod.Post, BookingPath, 400, "InvalidWeeks", Teacher, Slot[..^1] + ",\"weeks\":53}");
        await AssertError(HttpMethod.Post, BookingPath, 400, "InvalidWeeks", Teacher,
            """{"start":"9999-12-29T05:00Z","end":"9999-12-29T06:00Z","weeks":2}""");
        Assert.That((await Get("/bookings", Teacher)).GetArrayLength(), Is.EqualTo(52));
    }

    [TestCase("Development")]
    [TestCase("Production")]
    public async Task BadInput_HasSameJsonErrorContractInBothEnvironments(string environment)
    {
        StartHost(environment);
        foreach (var method in new[] { HttpMethod.Post, HttpMethod.Put })
        {
            var path = method == HttpMethod.Post ? BookingPath : $"{BookingPath}/{Guid.NewGuid()}";
            await AssertError(method, path, 400, "InvalidRequest", Student, "{");
            await AssertError(method, path, 400, "InvalidRequest", Student, "null");
            await AssertError(method, path, 400, "InvalidRequest", Student,
                """{"start":"2026-12-02T10:00","end":"2026-12-02T11:00+05:00"}""");
            await AssertError(method, path, 400, "InvalidRequest", Student,
                """{"start":"9999-12-31T23:59:59-05:00","end":"2026-12-02T11:00+05:00"}""");
            await AssertError(method, path, 400, "InvalidTimeRange", Student, "{}");
            await AssertError(method, path, 400, "InvalidTimeRange", Student,
                """{"start":null,"end":"2026-12-02T11:00+05:00"}""");
        }

        await AssertError(HttpMethod.Get, "/rooms/not-a-guid/schedule", 400, "InvalidRequest");
        await AssertError(HttpMethod.Get, $"{BookingPath}/not-a-guid", 400, "InvalidRequest");
        await AssertError(HttpMethod.Get, $"/rooms/{RoomId}/schedule?date=2026-02-30", 400, "InvalidDate");
        await AssertError(HttpMethod.Get, "/bookings", 400, "InvalidUserId");
        await AssertError(HttpMethod.Get, "/notifications", 404, "UserNotFound", Guid.NewGuid());
        await AssertError(HttpMethod.Post, BookingPath, 404, "UserNotFound", Guid.NewGuid(), Slot);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/notifications");
        request.Headers.Add("X-User-Id", "invalid");
        using var response = await _client.SendAsync(request);
        await ReadError(response, 400, "InvalidUserId");
        using var wrongContent = new StringContent("data", Encoding.UTF8, "text/plain");
        using var unsupported = await _client.PostAsync(BookingPath, wrongContent);
        await ReadError(unsupported, 415, "InvalidRequest");
        Assert.That((await Get("/bookings", Student)).GetArrayLength(), Is.Zero);
    }

    [Test]
    public async Task BusyStorageAndUnexpectedFailure_UseDistinctPublicErrors()
    {
        StartHost();
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA journal_mode = DELETE";
        Assert.That(command.ExecuteScalar(), Is.EqualTo("delete"));
        command.CommandText = "BEGIN EXCLUSIVE";
        command.ExecuteNonQuery();
        try
        {
            await AssertError(HttpMethod.Get, "/notifications", 503, "BookingStorageBusy", Student);
        }
        finally
        {
            command.CommandText = "ROLLBACK";
            command.ExecuteNonQuery();
        }

        command.CommandText = "DROP TABLE Notifications";
        command.ExecuteNonQuery();
        await AssertError(HttpMethod.Get, "/notifications", 500, "InternalError", Student);
    }

    [TestCase(true, 409, 1)]
    [TestCase(false, 201, 2)]
    public async Task ConcurrentPosts_ReloadFileBackedRoomBeforeApplyingRules(bool sameSlot, int secondStatus, int expectedBookings)
    {
        using var barrier = new Barrier(2);
        StartHost(readBarrier: barrier);
        const string adjacent = """{"start":"2026-12-02T11:00+05:00","end":"2026-12-02T12:00+05:00"}""";

        var first = Task.Run(() => Send(HttpMethod.Post, BookingPath, Student, Slot));
        var second = Task.Run(() => Send(HttpMethod.Post, BookingPath, Student, sameSlot ? Slot : adjacent));
        await Task.WhenAll(first, second);
        using var firstResponse = await first;
        using var secondResponse = await second;

        Assert.That(new[] { (int)firstResponse.StatusCode, (int)secondResponse.StatusCode },
            Is.EquivalentTo(new[] { 201, secondStatus }));
        if (sameSlot)
            await ReadError((int)firstResponse.StatusCode == 409 ? firstResponse : secondResponse, 409, "Overlap");
        Assert.That((await Get("/bookings", Student)).GetArrayLength(), Is.EqualTo(expectedBookings));
    }

    private void StartHost(string environment = "Production", UniversityCalendar? calendar = null, Barrier? readBarrier = null)
    {
        _client?.Dispose();
        _factory?.Dispose();
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environment);
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<RoomBookingDbContext>();
                services.RemoveAll<DbContextOptions<RoomBookingDbContext>>();
                services.AddDbContext<RoomBookingDbContext>(options => options.UseSqlite(_connectionString));
                services.AddSingleton<IClock>(new FixedClock(Now));
                if (calendar is not null)
                    services.AddSingleton(calendar);
                if (readBarrier is not null)
                    services.AddScoped<IRoomRepository>(sp =>
                        new ConcurrentRoomRepository(sp.GetRequiredService<RoomBookingDbContext>(), readBarrier));
            });
        });
        _client = _factory.CreateClient();
    }

    private void SaveFixture(Guid roomId, params (Guid Id, Guid Owner, DateTime Start, DateTime End)[] entries)
    {
        using var scope = _factory!.Services.CreateScope();
        var rooms = scope.ServiceProvider.GetRequiredService<IRoomRepository>();
        var users = scope.ServiceProvider.GetRequiredService<IUserRepository>();
        var room = rooms.FindById(roomId)!;
        rooms.Save(new Room(room.Id, room.Name, room.Capacity, entries.Select(entry =>
            new Booking(entry.Id, roomId, users.FindById(entry.Owner)!, new TimeSlot(entry.Start, entry.End)))));
    }

    private async Task<HttpResponseMessage> Send(HttpMethod method, string path, Guid? user = null, string? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (user is Guid id)
            request.Headers.Add("X-User-Id", id.ToString());
        if (body is not null)
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        return await _client.SendAsync(request);
    }

    private async Task<JsonElement> Get(string path, Guid? user = null)
    {
        using var response = await Send(HttpMethod.Get, path, user);
        return await Read(response, 200);
    }

    private async Task AssertError(HttpMethod method, string path, int status, string code, Guid? user = null, string? body = null)
    {
        using var response = await Send(method, path, user, body);
        await ReadError(response, status, code);
    }

    private static async Task ReadError(HttpResponseMessage response, int status, string code)
    {
        var result = await Read(response, status);
        Assert.That(result.EnumerateObject().Select(property => property.Name), Is.EquivalentTo(new[] { "code", "message" }));
        Assert.That(result.GetProperty("code").GetString(), Is.EqualTo(code));
        var message = result.GetProperty("message").GetString();
        Assert.That(message, Is.Not.Empty);
        if (status == 500)
            Assert.That(message, Is.EqualTo("Internal server error"));
    }

    private static async Task<JsonElement> Read(HttpResponseMessage response, int status)
    {
        Assert.That((int)response.StatusCode, Is.EqualTo(status), await response.Content.ReadAsStringAsync());
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/json"));
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private sealed class ConcurrentRoomRepository(RoomBookingDbContext db, Barrier readBarrier) : IRoomRepository
    {
        private readonly SqliteRoomRepository _rooms = new(db);
        private bool _firstRead = true;

        public Room? FindById(Guid roomId)
        {
            var room = _rooms.FindById(roomId);
            if (_firstRead)
            {
                _firstRead = false;
                if (!readBarrier.SignalAndWait(TimeSpan.FromSeconds(10)))
                    throw new TimeoutException("Both requests must read the room before either saves");
            }

            return room;
        }

        public IReadOnlyList<Room> GetAll() => _rooms.GetAll();
        public IReadOnlyList<ActiveBooking> GetActiveBookings(Guid userId, DateTime utcNow) => _rooms.GetActiveBookings(userId, utcNow);
        public void Save(Room room) => _rooms.Save(room);
        public void Save(Room room, IReadOnlyList<DisplacementNotification> notifications) => _rooms.Save(room, notifications);
    }
}
