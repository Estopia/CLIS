namespace Clis.Application.Modules.System;

public sealed class SystemInfoService
{
    public SystemInformation GetInfo() => new("CLIS API", "Cloud Laboratory Information System", "ok");
}
