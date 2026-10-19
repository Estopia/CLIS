using Clis.Application.Modules.System;
using Clis.Contracts.System;

namespace Clis.Api.Endpoints;

public static class SystemEndpoints
{
    public static IEndpointRouteBuilder MapSystemEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/v1/system/info", (SystemInfoService service) =>
        {
            var info = service.GetInfo();
            return TypedResults.Ok(new SystemInfoResponse(info.Name, info.Product, info.Status));
        })
        .WithName("GetSystemInfo")
        .AllowAnonymous();

        return endpoints;
    }
}
