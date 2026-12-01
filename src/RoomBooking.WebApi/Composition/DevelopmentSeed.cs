using RoomBooking.Domain.Rooms;
using RoomBooking.Domain.Users;

namespace RoomBooking.WebApi.Composition;

/// <summary>
/// Демо-данные для временного in-memory состава. Фиксированные идентификаторы
/// удобны для показа на предзащите: передавайте их в заголовке X-User-Id.
/// </summary>
internal static class DevelopmentSeed
{
    // Пользователи для демонстрации.
    public static readonly Guid StudentId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Guid TeacherId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    public static IReadOnlyList<Room> Rooms() => new[]
    {
        new Room(Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"), "Р-301", 30),
        new Room(Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"), "Р-302", 24),
        new Room(Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc"), "Переговорка 1", 8),
        new Room(Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd"), "Переговорка 2", 6),
    };

    public static IReadOnlyList<User> Users() => new[]
    {
        new User(StudentId, "Студент", UserRole.Student),
        new User(TeacherId, "Преподаватель", UserRole.Teacher),
    };
}
