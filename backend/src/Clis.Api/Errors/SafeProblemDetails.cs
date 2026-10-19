using System.Diagnostics;
using Clis.Api.Middleware;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;

namespace Clis.Api.Errors;

internal static class SafeProblemDetails
{
    public static async ValueTask WriteAsync(HttpContext context, IProblemDetailsService writer, int statusCode,
        CancellationToken cancellationToken)
    {
        var problem = new ProblemDetails
        {
            Status = statusCode,
            Title = ReasonPhrases.GetReasonPhrase(statusCode),
            Type = "about:blank"
        };
        problem.Extensions["traceId"] = Activity.Current?.Id ?? context.TraceIdentifier;
        problem.Extensions["correlationId"] = context.Items[CorrelationIdMiddleware.HeaderName];
        context.Response.StatusCode = statusCode;

        if (!await writer.TryWriteAsync(new ProblemDetailsContext { HttpContext = context, ProblemDetails = problem }))
        {
            await context.Response.WriteAsJsonAsync(problem, options: null,
                contentType: "application/problem+json", cancellationToken: cancellationToken);
        }
    }
}
