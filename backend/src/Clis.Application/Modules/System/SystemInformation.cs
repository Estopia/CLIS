namespace Clis.Application.Modules.System;

public sealed record SystemInformation
{
    public SystemInformation(string name, string product, string status)
    {
        Name = name;
        Product = product;
        Status = status;
    }

    public string Name { get; }
    public string Product { get; }
    public string Status { get; }
}
