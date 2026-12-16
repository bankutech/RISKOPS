using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RiskOps.Domain.Common;

namespace RiskOps.Api.Middleware;

public sealed class CorrelationIdMiddleware
{
    public const string HeaderName = "X-Correlation-Id";
    private readonly RequestDelegate _next;

    public CorrelationIdMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = context.Request.Headers[HeaderName].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(correlationId) || correlationId.Length > 80)
        {
            correlationId = Guid.NewGuid().ToString("N");
        }

        context.Items["CorrelationId"] = correlationId;
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });

        using (Serilog.Context.LogContext.PushProperty("CorrelationId", correlationId))
        {
            await _next(context);
        }
    }
}

public sealed class SecurityHeadersMiddleware
{
    private readonly RequestDelegate _next;

    public SecurityHeadersMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        // Register via OnStarting so ExceptionHandler's Response.Clear() cannot strip security headers on 4xx/5xx responses.
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            headers["X-Content-Type-Options"] = "nosniff";
            headers["X-Frame-Options"] = "DENY";
            headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            headers["Permissions-Policy"] = "geolocation=(), microphone=(), camera=()";

            // Skip strict CSP on Swagger UI so its inline styles/scripts render properly in Development
            if (!context.Request.Path.StartsWithSegments("/swagger"))
            {
                headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'; base-uri 'none'";
            }

            return Task.CompletedTask;
        });

        await _next(context);
    }
}

public sealed class GlobalExceptionHandler : IExceptionHandler
{
    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) => _logger = logger;

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var correlationId = httpContext.Items["CorrelationId"]?.ToString();

        var (status, title, detail, code, errors) = exception switch
        {
            ValidationException fv => (
                StatusCodes.Status400BadRequest,
                "Validation Failed",
                "One or more validation errors occurred.",
                "validation_error",
                fv.Errors.GroupBy(e => e.PropertyName)
                    .ToDictionary(
                        g => string.IsNullOrEmpty(g.Key) ? "request" : char.ToLowerInvariant(g.Key[0]) + g.Key[1..],
                        g => g.Select(e => e.ErrorMessage).Distinct().ToArray())),

            ValidationDomainException vd => (
                StatusCodes.Status400BadRequest,
                "Validation Failed",
                vd.Message,
                vd.Code,
                vd.Errors),

            NotFoundException nf => (
                StatusCodes.Status404NotFound,
                "Resource Not Found",
                nf.Message,
                nf.Code,
                null),

            ForbiddenException fb => (
                StatusCodes.Status403Forbidden,
                "Access Denied",
                fb.Message,
                fb.Code,
                null),

            ConflictException cf => (
                StatusCodes.Status409Conflict,
                "Conflict",
                cf.Message,
                cf.Code,
                null),

            DbUpdateConcurrencyException => (
                StatusCodes.Status409Conflict,
                "Concurrency Conflict",
                "This record was updated by another user. Refresh and try again.",
                "concurrency_conflict",
                null),

            ServiceUnavailableException su => (
                StatusCodes.Status503ServiceUnavailable,
                "Service Temporarily Unavailable",
                su.Message,
                su.Code,
                null),

            DomainException de => (
                StatusCodes.Status400BadRequest,
                "Business Rule Violation",
                de.Message,
                de.Code,
                null),

            _ => (
                StatusCodes.Status500InternalServerError,
                "Internal Server Error",
                "An unexpected error occurred while processing the request.",
                "internal_error",
                null)
        };

        if (status >= 500)
        {
            _logger.LogError(exception, "Unhandled exception (CorrelationId={CorrelationId})", correlationId);
        }
        else
        {
            _logger.LogWarning("Handled API error {Status} {Code} (CorrelationId={CorrelationId}): {Message}",
                status, code, correlationId, exception.Message);
        }

        var problem = new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = detail,
            Instance = httpContext.Request.Path,
            Extensions =
            {
                ["code"] = code,
                ["correlationId"] = correlationId
            }
        };

        if (errors is not null && errors.Count > 0)
        {
            problem.Extensions["errors"] = errors;
        }

        if (exception is ServiceUnavailableException unavailable)
        {
            httpContext.Response.Headers.RetryAfter = unavailable.RetryAfterSeconds.ToString();
        }

        httpContext.Response.StatusCode = status;
        httpContext.Response.ContentType = "application/problem+json";
        await httpContext.Response.WriteAsJsonAsync(problem, cancellationToken);
        return true;
    }
}
