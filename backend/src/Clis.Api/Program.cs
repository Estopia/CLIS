using Clis.Api.Endpoints;
using Clis.Api.Errors;
using Clis.Api.Middleware;
using Clis.Api.Security;
using Clis.Application.Modules.System;
using Clis.Infrastructure;
using Clis.Infrastructure.Configuration;
using Microsoft.AspNetCore.Diagnostics;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(options => options.IncludeScopes = true);
builder.Services.AddSingleton<SystemInfoService>();
builder.Services.AddClisInfrastructure(builder.Configuration);
builder.Services.AddClisApiKeyWrapping(builder.Configuration, builder.Environment);
builder.Services.AddClisAccessSessionStore(builder.Configuration);
builder.Services.AddClisAccessControl();
builder.Services.AddClisAccessStore();
builder.Services.AddHealthChecks();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

var observability = builder.Configuration.GetSection(ObservabilityOptions.SectionName).Get<ObservabilityOptions>() ?? new();
if (observability.Enabled)
{
    if (string.IsNullOrWhiteSpace(observability.ConnectionString))
    {
        throw new InvalidOperationException("Enabled observability requires Observability:ConnectionString.");
    }

    builder.Services.AddApplicationInsightsTelemetry(options => options.ConnectionString = observability.ConnectionString);
}

if (builder.Environment.IsDevelopment())
{
    builder.Services.AddOpenApi();
    builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
        .WithOrigins("http://localhost:3000")
        .WithMethods("GET")
        .WithHeaders(CorrelationIdMiddleware.HeaderName, "Content-Type")
        .WithExposedHeaders(CorrelationIdMiddleware.HeaderName)));
}

var app = builder.Build();
app.UseRouting();
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseExceptionHandler(new ExceptionHandlerOptions { SuppressDiagnosticsCallback = _ => true });
app.UseStatusCodePages(async context => await SafeProblemDetails.WriteAsync(context.HttpContext,
    context.HttpContext.RequestServices.GetRequiredService<IProblemDetailsService>(),
    context.HttpContext.Response.StatusCode, context.HttpContext.RequestAborted));

if (app.Environment.IsDevelopment())
{
    app.UseCors();
    app.MapOpenApi().AllowAnonymous();
}

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapHealthChecks("/health").AllowAnonymous();
app.MapSystemEndpoints();
app.MapAccessStoreEndpoints();
app.MapFallback("/{**path}", () => Results.NotFound()).AllowAnonymous();
app.Run();

public partial class Program;
