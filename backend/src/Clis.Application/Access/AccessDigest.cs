namespace Clis.Application.Access;

public static class AccessDigest
{
    public const int Length = 64;

    public static bool IsValid(string? value) =>
        value is { Length: Length } && value.All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f');
}
