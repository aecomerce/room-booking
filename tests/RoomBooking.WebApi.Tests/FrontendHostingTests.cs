using System.Net;

namespace RoomBooking.WebApi.Tests;

[TestFixture]
public sealed class FrontendHostingTests
{
    [TestCase("/", "text/html", "<title>RoomBooking</title>")]
    [TestCase("/index.html", "text/html", "js/app.js")]
    [TestCase("/css/styles.css", "text/css", "--background: #F5F7FB")]
    [TestCase("/js/app.js", "text/javascript", "createUniversityTime")]
    [TestCase("/js/api.js", "text/javascript", "X-User-Id")]
    [TestCase("/js/time.js", "text/javascript", "Intl.DateTimeFormat")]
    public async Task FrontendFiles_AreServedFromTheApiOrigin(string path, string mediaType, string expectedContent)
    {
        using var factory = new WebApiFactory();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(path);
        var content = await response.Content.ReadAsStringAsync();

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo(mediaType));
            Assert.That(content, Does.Contain(expectedContent));
        });
    }

    [TestCase("/configuration", HttpStatusCode.OK, "universityTimeZone")]
    [TestCase("/rooms", HttpStatusCode.OK, "[")]
    [TestCase("/users", HttpStatusCode.OK, "[")]
    [TestCase("/bookings", HttpStatusCode.BadRequest, "InvalidUserId")]
    [TestCase("/notifications", HttpStatusCode.BadRequest, "InvalidUserId")]
    [TestCase("/rooms/11111111-1111-1111-1111-111111111111/schedule", HttpStatusCode.NotFound, "RoomNotFound")]
    public async Task ApiRoutes_RetainTheirJsonContract(string path, HttpStatusCode status, string expectedContent)
    {
        using var factory = new WebApiFactory();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(path);
        var content = await response.Content.ReadAsStringAsync();

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(status));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/json"));
            Assert.That(content, Does.Contain(expectedContent));
        });
    }
}
