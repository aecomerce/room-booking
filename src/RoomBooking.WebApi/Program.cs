using RoomBooking.Application.Abstractions;
using RoomBooking.Application.Bookings;
using RoomBooking.Domain.Results;
using RoomBooking.Domain.Rules;
using RoomBooking.WebApi.Composition;
using RoomBooking.WebApi.Contracts;
using RoomBooking.WebApi.ErrorMapping;

var builder = WebApplication.CreateBuilder(args);

// Временная сборка зависимостей: реализаций Infrastructure ещё нет, поэтому здесь
// регистрируются простые in-memory-реализации. Когда участник 4 добавит
// AddRoomBooking в Infrastructure, эти строки заменяются одним вызовом
// builder.Services.AddRoomBooking(...).
builder.Services.AddSingleton(BookingPolicy.CreateDefault());
builder.Services.AddSingleton<IRoomRepository>(new DevelopmentRoomRepository(DevelopmentSeed.Rooms()));
builder.Services.AddSingleton<IUserRepository>(new DevelopmentUserRepository(DevelopmentSeed.Users()));
builder.Services.AddSingleton<IClock>(new DevelopmentClock());
builder.Services.AddSingleton<INotificationSender, DevelopmentNotificationSender>();
builder.Services.AddScoped<BookingService>();

var app = builder.Build();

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

    if (request.Weeks is < 1)
    {
        return Results.Json(
            new ErrorResponse("InvalidWeeks", "Weeks must be at least 1"),
            statusCode: StatusCodes.Status400BadRequest);
    }

    var result = service.BookWeekly(roomId, userId, request.Start, request.End, request.Weeks ?? 1);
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

    var result = service.Reschedule(roomId, bookingId, userId, request.Start, request.End);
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
    error = Results.Json(
        new ErrorResponse("InvalidUserId", "X-User-Id header must contain a valid user id"),
        statusCode: StatusCodes.Status400BadRequest);
    return false;
}

// Делает класс Program доступным для WebApplicationFactory в тестах.
public partial class Program { }
