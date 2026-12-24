using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using RoomBooking.Domain.Rooms;
using RoomBooking.Domain.Scheduling;
using RoomBooking.Domain.Users;

namespace RoomBooking.WebApi.Tests;

[TestFixture]
public class BookingApiTests
{
    // Среда, 2 декабря 2026, 10:00 - рабочий день и позже фиксированных часов (1 декабря 09:00).
    private static readonly DateTime WednesdayTen = new(2026, 12, 2, 5, 0, 0, DateTimeKind.Utc);

    private WebApiFactory _factory = null!;
    private HttpClient _client = null!;
    private Room _room = null!;
    private User _student = null!;
    private User _teacher = null!;

    [SetUp]
    public void SetUp()
    {
        _factory = new WebApiFactory();
        _client = _factory.CreateClient();

        _room = new Room(Guid.NewGuid(), "Р-401", 30);
        _student = new User(Guid.NewGuid(), "Студент", UserRole.Student);
        _teacher = new User(Guid.NewGuid(), "Преподаватель", UserRole.Teacher);

        _factory.Rooms.Add(_room);
        _factory.Users.Add(_student);
        _factory.Users.Add(_teacher);
    }

    [TearDown]
    public void TearDown()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [Test]
    public async Task Book_ReturnsCreated_WhenBookingSucceeds()
    {
        var response = await PostBooking(_room.Id, _student.Id, WednesdayTen, WednesdayTen.AddHours(1));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
    }

    [Test]
    public async Task Book_ReturnsConflict_WhenOverlapping()
    {
        await PostBooking(_room.Id, _student.Id, WednesdayTen, WednesdayTen.AddHours(2));

        var response = await PostBooking(
            _room.Id, _student.Id, WednesdayTen.AddHours(1), WednesdayTen.AddHours(3));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
    }

    [Test]
    public async Task Book_ReturnsNotFound_ForUnknownRoom()
    {
        var response = await PostBooking(Guid.NewGuid(), _student.Id, WednesdayTen, WednesdayTen.AddHours(1));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task Cancel_ReturnsForbidden_ForForeignBooking()
    {
        var bookingId = await BookAndGetId(_room.Id, _student.Id, WednesdayTen, WednesdayTen.AddHours(1));

        var request = new HttpRequestMessage(HttpMethod.Delete, $"/rooms/{_room.Id}/bookings/{bookingId}");
        request.Headers.Add("X-User-Id", _teacher.Id.ToString());

        var response = await _client.SendAsync(request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task Book_ReturnsBadRequest_WhenStartMissing()
    {
        var response = await PostJson(
            $"/rooms/{_room.Id}/bookings",
            _student.Id,
            """{ "end": "2026-12-02T11:00:00+05:00" }""");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Book_ReturnsBadRequest_WhenEndMissing()
    {
        var response = await PostJson(
            $"/rooms/{_room.Id}/bookings",
            _student.Id,
            """{ "start": "2026-12-02T10:00:00+05:00" }""");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Book_ReturnsBadRequest_WhenWeeksIsZero()
    {
        var response = await PostJson(
            $"/rooms/{_room.Id}/bookings",
            _student.Id,
            """{ "start": "2026-12-02T10:00:00+05:00", "end": "2026-12-02T11:00:00+05:00", "weeks": 0 }""");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Book_ReturnsBadRequest_WhenWeeksOverflows()
    {
        var response = await PostJson(
            $"/rooms/{_room.Id}/bookings",
            _student.Id,
            """{ "start": "2026-12-02T10:00:00+05:00", "end": "2026-12-02T11:00:00+05:00", "weeks": 2147483647 }""");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task ExplicitOffsets_IdentifyTheSameBookingAndResponsesUseZ()
    {
        var path = $"/rooms/{_room.Id}/bookings";
        using var first = await PostJson(path, _student.Id,
            """{"start":"2026-12-02T10:00:00+05:00","end":"2026-12-02T11:00:00+05:00"}""");
        Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        using var created = JsonDocument.Parse(await first.Content.ReadAsStringAsync());
        var id = created.RootElement[0].GetProperty("id").GetGuid();
        Assert.That(created.RootElement[0].GetProperty("start").GetString(), Is.EqualTo("2026-12-02T05:00:00Z"));

        using var conflict = await PostJson(path, _student.Id,
            """{"start":"2026-12-02T05:00Z","end":"2026-12-02T06:00Z"}""");
        Assert.That(conflict.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));

        using var moved = await PostJson($"{path}/{id}", _student.Id,
            """{"start":"2026-12-02T13:00:00+05:00","end":"2026-12-02T14:00:00+05:00"}""", HttpMethod.Put);
        Assert.That(moved.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var movedBody = JsonDocument.Parse(await moved.Content.ReadAsStringAsync());
        Assert.That(movedBody.RootElement.GetProperty("start").GetString(), Is.EqualTo("2026-12-02T08:00:00Z"));
        Assert.That(movedBody.RootElement.GetProperty("id").GetGuid(), Is.EqualTo(id));
    }

    [TestCase("2026-12-02T10:00:00")]
    [TestCase("2026-12-02")]
    [TestCase("2026-12-02T10:00:00+15:30")]
    [TestCase("invalid")]
    public async Task PostAndPut_RejectInvalidOrMissingOffset(string invalid)
    {
        var path = $"/rooms/{_room.Id}/bookings";
        var json = JsonSerializer.Serialize(new { start = invalid, end = "2026-12-02T11:00:00+05:00" });
        using var post = await PostJson(path, _student.Id, json);
        using var put = await PostJson($"{path}/{Guid.NewGuid()}", _student.Id, json, HttpMethod.Put);
        Assert.That(post.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(put.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [TestCase("2026-12-02T02:59:59Z", "2026-12-02T04:00Z", 422, "OutsideWorkingHours")]
    [TestCase("2026-12-02T03:00Z", "2026-12-02T04:00Z", 201, null)]
    [TestCase("2026-12-02T16:00Z", "2026-12-02T17:00Z", 201, null)]
    [TestCase("2026-12-02T16:00Z", "2026-12-02T17:00:01Z", 422, "OutsideWorkingHours")]
    [TestCase("2026-12-02T18:30Z", "2026-12-02T19:30Z", 422, "OutsideWorkingHours")]
    [TestCase("2026-12-04T20:00Z", "2026-12-04T21:00Z", 422, "WeekendNotAllowed")]
    public async Task Book_UsesUniversityCalendar(string start, string end, int status, string? code)
    {
        using var response = await PostJson($"/rooms/{_room.Id}/bookings", _student.Id,
            JsonSerializer.Serialize(new { start, end }));
        Assert.That((int)response.StatusCode, Is.EqualTo(status));
        if (code is not null)
        {
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.That(json.RootElement.GetProperty("code").GetString(), Is.EqualTo(code));
        }
    }

    [Test]
    public async Task Configuration_OnlyExposesTheIanaZone()
    {
        using var response = await _client.GetAsync("/configuration");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var properties = body.RootElement.EnumerateObject().ToArray();
        Assert.That(properties.Select(property => property.Name), Is.EqualTo(new[] { "universityTimeZone" }));
        Assert.That(properties[0].Value.GetString(), Is.EqualTo("Asia/Yekaterinburg"));
    }

    [Test]
    public async Task Schedule_UsesLocalDayIntersectionAndExclusiveEnd()
    {
        var midnight = new DateTime(2026, 12, 2, 19, 0, 0, DateTimeKind.Utc);
        var crossing = new Booking(Guid.NewGuid(), _room.Id, _student,
            new TimeSlot(midnight.AddMinutes(-30), midnight.AddMinutes(30)));
        _factory.Rooms.Add(new Room(_room.Id, _room.Name, _room.Capacity, new[] { crossing }));
        var otherId = Guid.NewGuid();
        var endingAtBoundary = new Booking(Guid.NewGuid(), otherId, _teacher,
            new TimeSlot(midnight.AddHours(-1), midnight));
        _factory.Rooms.Add(new Room(otherId, "Р-402", 20, new[] { endingAtBoundary }));

        foreach (var date in new[] { "2026-12-02", "2026-12-03" })
        {
            using var body = await ReadSchedule(_room.Id, date);
            var item = body.RootElement.GetProperty("bookings").EnumerateArray().Single();
            Assert.That(item.GetProperty("id").GetGuid(), Is.EqualTo(crossing.Id));
            Assert.That(item.GetProperty("start").GetString(), Is.EqualTo("2026-12-02T18:30:00Z"));
        }

        using var before = await ReadSchedule(otherId, "2026-12-02");
        using var after = await ReadSchedule(otherId, "2026-12-03");
        Assert.That(before.RootElement.GetProperty("bookings").GetArrayLength(), Is.EqualTo(1));
        Assert.That(after.RootElement.GetProperty("bookings").GetArrayLength(), Is.Zero);

        using var invalid = await _client.GetAsync($"/rooms/{_room.Id}/schedule?date=12/02/2026");
        Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Series_RejectsAnInteriorGapWithoutDisplacingOrNotifying()
    {
        UseCalendarWithWorkingHoursTransition();
        var slot = new TimeSlot(new DateTime(2027, 3, 7, 14, 0, 0, DateTimeKind.Utc),
            new DateTime(2027, 3, 7, 17, 0, 0, DateTimeKind.Utc));
        var existing = new Booking(Guid.NewGuid(), _room.Id, _student, slot);
        _factory.Rooms.Add(new Room(_room.Id, _room.Name, _room.Capacity, new[] { existing }));
        using var response = await PostJson($"/rooms/{_room.Id}/bookings", _teacher.Id,
            """{"start":"2027-03-07T09:00:00-05:00","end":"2027-03-07T12:00:00-05:00","weeks":2}""");
        using var error = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.That((int)response.StatusCode, Is.EqualTo(422));
        Assert.That(error.RootElement.GetProperty("code").GetString(), Is.EqualTo("InvalidLocalTime"));
        Assert.That(_factory.Rooms.FindById(_room.Id)!.Bookings.Select(booking => booking.Id), Is.EqualTo(new[] { existing.Id }));
        Assert.That(_factory.Notifications.Notified, Is.Empty);
    }

    [Test]
    public async Task ExplicitOffset_IsAllowedInTheRepeatedLocalHour()
    {
        UseCalendarWithWorkingHoursTransition();
        using var response = await PostJson($"/rooms/{_room.Id}/bookings", _teacher.Id,
            """{"start":"2027-11-07T09:30:00-05:00","end":"2027-11-07T10:30:00-05:00"}""");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
    }

    private async Task<JsonDocument> ReadSchedule(Guid roomId, string date)
    {
        using var response = await _client.GetAsync($"/rooms/{roomId}/schedule?date={date}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }

    private void UseCalendarWithWorkingHoursTransition()
    {
        _client.Dispose();
        _factory.Dispose();

        var transitionTime = new DateTime(1, 1, 1, 10, 0, 0);
        var start = TimeZoneInfo.TransitionTime.CreateFloatingDateRule(transitionTime, 3, 2, DayOfWeek.Sunday);
        var end = TimeZoneInfo.TransitionTime.CreateFloatingDateRule(transitionTime, 11, 1, DayOfWeek.Sunday);
        var rule = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(new DateTime(2027, 1, 1),
            new DateTime(2027, 12, 31), TimeSpan.FromHours(1), start, end);
        var zone = TimeZoneInfo.CreateCustomTimeZone("Test/Workday", TimeSpan.FromHours(-5), "Test", "Standard", "Daylight", new[] { rule });
        _factory = new WebApiFactory(new UniversityCalendar(zone));
        _client = _factory.CreateClient();
        _factory.Rooms.Add(_room);
        _factory.Users.Add(_student);
        _factory.Users.Add(_teacher);
    }

    private async Task<HttpResponseMessage> PostBooking(Guid roomId, Guid userId, DateTime start, DateTime end)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/rooms/{roomId}/bookings");
        request.Headers.Add("X-User-Id", userId.ToString());
        request.Content = JsonContent.Create(new { start, end });
        return await _client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> PostJson(string url, Guid userId, string json, HttpMethod? method = null)
    {
        var request = new HttpRequestMessage(method ?? HttpMethod.Post, url);
        request.Headers.Add("X-User-Id", userId.ToString());
        request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        return await _client.SendAsync(request);
    }

    private async Task<Guid> BookAndGetId(Guid roomId, Guid userId, DateTime start, DateTime end)
    {
        var response = await PostBooking(roomId, userId, start, end);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var body = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(body);
        return document.RootElement[0].GetProperty("id").GetGuid();
    }
}
