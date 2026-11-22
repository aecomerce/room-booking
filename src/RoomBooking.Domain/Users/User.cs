namespace RoomBooking.Domain.Users;

/// <summary>
/// Пользователь системы. Сущность: идентичность определяется Id, а не именем.
/// </summary>
public sealed class User
{
    public User(Guid id, string name, UserRole role)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("User name must not be empty", nameof(name));

        Id = id;
        Name = name;
        Role = role;
    }

    public Guid Id { get; }
    public string Name { get; }
    public UserRole Role { get; }

    /// <summary>
    /// Может ли бронь этого пользователя вытеснить бронь другого.
    /// </summary>
    public bool HasPriorityOver(User other) =>
        Role == UserRole.Teacher && other.Role == UserRole.Student;

    public override bool Equals(object? obj) => obj is User other && Id == other.Id;

    public override int GetHashCode() => Id.GetHashCode();
}
