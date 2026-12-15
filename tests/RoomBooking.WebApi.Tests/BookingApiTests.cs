using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using RoomBooking.Domain.Rooms;
using RoomBooking.Domain.Users;

namespace RoomBooking.WebApi.Tests;

[TestFixture]
public class BookingApiTests
{
    // Среда, 2 декабря 2026, 10:00 - рабочий день и позже фиксированных часов (1 декабря 09:00).
    private static readonly DateTime WednesdayTen = new(2026, 12, 2, 10, 0, 0);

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
            """{ "end": "2026-12-02T11:00:00" }""");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Book_ReturnsBadRequest_WhenEndMissing()
    {
        var response = await PostJson(
            $"/rooms/{_room.Id}/bookings",
            _student.Id,
            """{ "start": "2026-12-02T10:00:00" }""");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Book_ReturnsBadRequest_WhenWeeksIsZero()
    {
        var response = await PostJson(
            $"/rooms/{_room.Id}/bookings",
            _student.Id,
            """{ "start": "2026-12-02T10:00:00", "end": "2026-12-02T11:00:00", "weeks": 0 }""");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Book_ReturnsBadRequest_WhenWeeksOverflows()
    {
        var response = await PostJson(
            $"/rooms/{_room.Id}/bookings",
            _student.Id,
            """{ "start": "2026-12-02T10:00:00", "end": "2026-12-02T11:00:00", "weeks": 2147483647 }""");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    private async Task<HttpResponseMessage> PostBooking(Guid roomId, Guid userId, DateTime start, DateTime end)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/rooms/{roomId}/bookings");
        request.Headers.Add("X-User-Id", userId.ToString());
        request.Content = JsonContent.Create(new { start, end });
        return await _client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> PostJson(string url, Guid userId, string json)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url);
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
