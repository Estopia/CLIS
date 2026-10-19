namespace Clis.Application.Access;

public sealed class AccessStoreUnavailableException : Exception
{
    public AccessStoreUnavailableException() : base("The access store is unavailable.") { }
}
