using Microsoft.EntityFrameworkCore;
using RoomBooking.Application.Bookings;
using RoomBooking.Domain.Results;
using RoomBooking.Infrastructure;
using RoomBooking.WebApi.Contracts;
using RoomBooking.WebApi.ErrorMapping;


var builder = WebApplication.CreateBuilder(args);

// Хранилище, часы, уведомления, политика и BookingService регистрируются в одном
// месте - методом AddRoomBooking из Infrastructure.
var connectionString = builder.Configuration.GetConnectionString("RoomBooking")
    ?? "Data Source=roombooking.db";

builder.Services.AddRoomBooking(connectionString);

var app = builder.Build();

// Создаём схему БД и начальные данные.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<RoomBookingDbContext>();
    db.Database.EnsureCreated();
}

// Необработанные исключения → 500 с общим сообщением, подробности - в лог.
app.Use(async (context, next) =>
{
    try
    {
        await next(context);
    }
    catch (Exception exception)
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

app.MapGet("/rooms", GetRooms);
app.MapGet("/rooms/{roomId:guid}/schedule", GetSchedule);
app.MapPost("/rooms/{roomId:guid}/bookings", CreateBooking);
app.MapPut("/rooms/{roomId:guid}/bookings/{bookingId:guid}", RescheduleBooking);
app.MapDelete("/rooms/{roomId:guid}/bookings/{bookingId:guid}", CancelBooking);

app.Run();

static IResult GetRooms(BookingService service) =>
    Results.Ok(service.GetRooms().Select(RoomDto.From).ToList());

static IResult GetSchedule(Guid roomId, DateOnly? date, BookingService service)
{
    var room = service.GetRooms().FirstOrDefault(candidate => candidate.Id == roomId);
    if (room is null)
        return Error(BookingError.RoomNotFound(roomId));

    var day = date ?? DateOnly.FromDateTime(DateTime.Now);
    var bookings = room.GetBookingsOn(day).Select(BookingDto.From).ToList();
    return Results.Ok(new RoomScheduleDto(roomId, day, bookings));
}

static IResult CreateBooking(
    Guid roomId,
    CreateBookingRequest request,
    BookingService service,
    HttpContext context)
{
    if (!TryGetUserId(context, out var userId, out var error))
        return error;

    if (!TryValidateTimeRange(request.Start, request.End, out error))
        return error;

    var weeks = request.Weeks ?? 1;
    if (!TryValidateWeeks(weeks, request.End!.Value, out error))
        return error;

    var result = service.BookWeekly(roomId, userId, request.Start!.Value, request.End!.Value, weeks);
    if (!result.IsSuccess)
        return Error(result.Error!);

    var created = result.Created.Select(BookingDto.From).ToList();
    return Results.Created($"/rooms/{roomId}/bookings/{created[0].Id}", created);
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

    var result = service.Reschedule(roomId, bookingId, userId, request.Start!.Value, request.End!.Value);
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
        && Guid.TryParse(values.FirstOrDefault(), out userId))
    {
        error = null!;
        return true;
    }

    userId = Guid.Empty;
    error = BadRequest("InvalidUserId", "X-User-Id header must contain a valid user id");
    return false;
}

static bool TryValidateTimeRange(DateTime? start, DateTime? end, out IResult error)
{
    if (start is null || end is null)
    {
        error = BadRequest("InvalidTimeRange", "start and end are required");
        return false;
    }

    error = null!;
    return true;
}

static bool TryValidateWeeks(int weeks, DateTime end, out IResult error)
{
    if (weeks < 1)
    {
        error = BadRequest("InvalidWeeks", "Weeks must be at least 1");
        return false;
    }

    // Последняя дата серии (end + 7 * (weeks-1) дней) должна помещаться в DateTime,
    // не переполняя TimeSpan в Recurrence.Weekly.
    var maxWeeks = (int)((DateTime.MaxValue - end).TotalDays / 7) + 1;
    if (weeks > maxWeeks)
    {
        error = BadRequest("InvalidWeeks", "Weeks is too large to represent the series");
        return false;
    }

    error = null!;
    return true;
}

static IResult BadRequest(string code, string message) =>
    Results.Json(new ErrorResponse(code, message), statusCode: StatusCodes.Status400BadRequest);

// Делает класс Program доступным для WebApplicationFactory в тестах.
public partial class Program { }
