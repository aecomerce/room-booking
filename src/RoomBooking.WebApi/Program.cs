using System.Globalization;
using RoomBooking.Application.Abstractions;
using RoomBooking.Application.Bookings;
using RoomBooking.Application.Notifications;
using RoomBooking.Domain.Results;
using RoomBooking.Domain.Scheduling;
using RoomBooking.Infrastructure;
using RoomBooking.WebApi.Contracts;
using RoomBooking.WebApi.ErrorMapping;
const string BookingRoute = "GetBooking";
var builder = WebApplication.CreateBuilder(args);

// Хранилище, часы, уведомления, политика и BookingService регистрируются в одном
// месте - методом AddRoomBooking из Infrastructure.
var connectionString = builder.Configuration.GetConnectionString("RoomBooking")
    ?? DependencyInjection.DefaultConnectionString;

builder.Services.AddRoomBooking(connectionString,
    builder.Configuration[DependencyInjection.TimeZoneConfigurationKey]);
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new ExplicitOffsetConverter()));
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);

var app = builder.Build();

// Создаём схему БД и начальные данные.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<RoomBookingDbContext>();
    db.InitializeUtcStorage();
}

// Необработанные исключения → 500 с общим сообщением, подробности - в лог.
app.Use(async (context, next) =>
{
    try
    {
        await next(context);
        if (!context.Response.HasStarted && context.Response.ContentType is null
            && context.Response.StatusCode is StatusCodes.Status400BadRequest or StatusCodes.Status415UnsupportedMediaType)
        {
            context.Response.ContentLength = null;
            await InvalidRequest(context.Response.StatusCode).ExecuteAsync(context);
        }
    }
    catch (BadHttpRequestException exception) when (!context.Response.HasStarted)
    {
        await InvalidRequest(exception.StatusCode).ExecuteAsync(context);
    }
    catch (BookingWriteConflictException) when (!context.Response.HasStarted)
    {
        await Error(BookingError.BookingStorageBusy()).ExecuteAsync(context);
    }
    catch (Exception exception) when (!context.Response.HasStarted)
    {
        context.Response.Clear();
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;

        var logger = context.RequestServices.GetRequiredService<ILogger<Program>>();
        logger.LogError(
            exception,
            "Unhandled exception while processing {Method} {Path}",
            context.Request.Method,
            context.Request.Path);

        await context.Response.WriteAsJsonAsync(
            new ErrorResponse("InternalError", "Internal server error"));
    }
});

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/configuration", (UniversityCalendar calendar) =>
    Results.Ok(new { universityTimeZone = calendar.TimeZoneId }));
app.MapGet("/users", (BookingService service) => Results.Ok(service.GetUsers().Select(UserDto.From).ToList()));
app.MapGet("/rooms", GetRooms);
app.MapGet("/rooms/{roomId}/schedule", GetSchedule);
app.MapGet("/rooms/{roomId}/bookings/{bookingId}", GetBooking).WithName(BookingRoute);
app.MapPost("/rooms/{roomId}/bookings", CreateBooking);
app.MapPut("/rooms/{roomId}/bookings/{bookingId}", RescheduleBooking);
app.MapDelete("/rooms/{roomId}/bookings/{bookingId}", CancelBooking);
app.MapGet("/bookings", GetActiveBookings);
app.MapGet("/notifications", GetNotifications);

app.Run();

static IResult GetRooms(BookingService service) =>
    Results.Ok(service.GetRooms().Select(RoomDto.From).ToList());

static IResult GetSchedule(Guid roomId, string? date, BookingService service)
{
    var day = service.CurrentUniversityDate;
    if (date is not null && (!DateOnly.TryParseExact(date, "yyyy-MM-dd",
        CultureInfo.InvariantCulture, DateTimeStyles.None, out day) || day == DateOnly.MaxValue))
        return BadRequest("InvalidDate", "Use a representable calendar day in YYYY-MM-DD format");

    var schedule = service.GetDaySchedule(roomId, day);
    return schedule is null
        ? Error(BookingError.RoomNotFound(roomId))
        : Results.Ok(new RoomScheduleDto(roomId, day, schedule.Bookings.Select(BookingDto.From).ToList(),
            schedule.FreeSlots.Select(slot => new FreeSlotDto(slot.Start, slot.End)).ToList()));
}

static IResult GetBooking(Guid roomId, Guid bookingId, BookingService service)
{
    var (booking, error) = service.GetBooking(roomId, bookingId);
    return booking is null ? Error(error!) : Results.Ok(BookingDto.From(booking));
}

static IResult GetActiveBookings(BookingService service, HttpContext context)
{
    if (!TryGetKnownUserId(context, service, out var userId, out var error))
        return error;

    return Results.Ok(service.GetActiveBookings(userId).Select(ActiveBookingDto.From).ToList());
}

static IResult GetNotifications(INotificationReader reader, BookingService service, HttpContext context)
{
    if (!TryGetKnownUserId(context, service, out var userId, out var error))
        return error;

    return Results.Ok(reader.GetForUser(userId).Select(NotificationDto.From).ToList());
}

static IResult CreateBooking(
    Guid roomId,
    CreateBookingRequest request,
    BookingService service,
    LinkGenerator links,
    HttpContext context)
{
    if (!TryGetUserId(context, out var userId, out var error))
        return error;

    if (!TryValidateTimeRange(request.Start, request.End, out error))
        return error;

    var weeks = request.Weeks ?? 1;
    var result = service.BookWeekly(roomId, userId, request.Start!.Value.UtcDateTime, request.End!.Value.UtcDateTime, weeks);
    if (!result.IsSuccess)
        return Error(result.Error!);

    var created = result.Created.Select(BookingDto.From).ToList();
    var location = links.GetPathByName(context, BookingRoute, new { roomId, bookingId = created[0].Id })
        ?? throw new InvalidOperationException("Booking route is unavailable");
    return Results.Created(location, created);
}

static IResult RescheduleBooking(
    Guid roomId,
    Guid bookingId,
    RescheduleBookingRequest request,
    BookingService service,
    HttpContext context)
{
    if (!TryGetUserId(context, out var userId, out var error))
        return error;

    if (!TryValidateTimeRange(request.Start, request.End, out error))
        return error;

    var result = service.Reschedule(roomId, bookingId, userId, request.Start!.Value.UtcDateTime, request.End!.Value.UtcDateTime);
    if (!result.IsSuccess)
        return Error(result.Error!);

    return Results.Ok(BookingDto.From(result.Created[0]));
}

static IResult CancelBooking(
    Guid roomId,
    Guid bookingId,
    BookingService service,
    HttpContext context)
{
    if (!TryGetUserId(context, out var userId, out var error))
        return error;

    var result = service.Cancel(roomId, bookingId, userId);
    return result.IsSuccess
        ? Results.NoContent()
        : Error(result.Error!);
}

// Единственная точка перевода BookingError в HTTP-ответ на весь API.
static IResult Error(BookingError error) =>
    Results.Json(
        new ErrorResponse(error.Code.ToString(), error.Message),
        statusCode: BookingErrorMapper.ToStatusCode(error.Code));

static bool TryGetUserId(HttpContext context, out Guid userId, out IResult error)
{
    if (context.Request.Headers.TryGetValue("X-User-Id", out var values)
        && values.Count == 1 && Guid.TryParse(values[0], out userId))
    {
        error = null!;
        return true;
    }

    userId = Guid.Empty;
    error = BadRequest("InvalidUserId", "X-User-Id header must contain a valid user id");
    return false;
}

static bool TryGetKnownUserId(HttpContext context, BookingService service, out Guid userId, out IResult error)
{
    if (!TryGetUserId(context, out userId, out error))
        return false;
    if (service.UserExists(userId))
        return true;

    error = Error(BookingError.UserNotFound(userId));
    return false;
}

static bool TryValidateTimeRange(DateTimeOffset? start, DateTimeOffset? end, out IResult error)
{
    if (start is null || end is null)
    {
        error = BadRequest("InvalidTimeRange", "start and end are required");
        return false;
    }

    error = null!;
    return true;
}

static IResult BadRequest(string code, string message) =>
    Results.Json(new ErrorResponse(code, message), statusCode: StatusCodes.Status400BadRequest);

static IResult InvalidRequest(int statusCode) =>
    Results.Json(new ErrorResponse("InvalidRequest",
        "Check the request format and use ISO 8601 with an explicit offset or Z for times."),
        statusCode: statusCode);

// Делает класс Program доступным для WebApplicationFactory в тестах.
public partial class Program { }
