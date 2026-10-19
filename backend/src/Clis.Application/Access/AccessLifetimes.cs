namespace Clis.Application.Access;

public static class AccessLifetimes
{
    public static readonly TimeSpan Transaction = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan Session = TimeSpan.FromMinutes(15);
}
