using Microsoft.AspNetCore.Diagnostics;

namespace Clis.Api.Errors;

public sealed class GlobalExceptionHandler(IProblemDetailsService problemDetails, ILogger<GlobalExceptionHandler> logger)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        logger.LogError("An unhandled request failure occurred. Exception type: {ExceptionType}", exception.GetType().Name);
        await SafeProblemDetails.WriteAsync(httpContext, problemDetails,
            StatusCodes.Status500InternalServerError, cancellationToken);
        return true;
    }
}
