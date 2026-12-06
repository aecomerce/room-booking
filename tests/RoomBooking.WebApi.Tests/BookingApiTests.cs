using System.Net;
using System.Net.Http.Json;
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

    private async Task<HttpResponseMessage> PostBooking(Guid roomId, Guid userId, DateTime start, DateTime end)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/rooms/{roomId}/bookings");
        request.Headers.Add("X-User-Id", userId.ToString());
        request.Content = JsonContent.Create(new { start, end });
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
