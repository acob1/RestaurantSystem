using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Restaurant.Domain;

namespace Restaurant.API;

/// <summary>Maps expected domain failures to ProblemDetails. Anything else stays a detail-free 500.</summary>
public sealed class ErrorHandler(IProblemDetailsService problems, ILogger<ErrorHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        var (status, message) = exception switch
        {
            NotFoundException x => (StatusCodes.Status404NotFound, x.Message),
            ConflictException x => (StatusCodes.Status409Conflict, x.Message),
            BusinessRuleException x => (StatusCodes.Status400BadRequest, x.Message),
            // Only guard clauses written in this solution have messages meant for callers.
            ArgumentException x when x.Source?.StartsWith("Restaurant.", StringComparison.Ordinal) == true =>
                (StatusCodes.Status400BadRequest, x.Message.Split(" (Parameter", 2)[0]),
            DbUpdateConcurrencyException => (StatusCodes.Status409Conflict, "The record was changed by someone else. Reload and try again."),
            DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } } =>
                (StatusCodes.Status409Conflict, "A record with the same unique value already exists."),
            BadHttpRequestException x => (x.StatusCode, "The request could not be read."),
            _ => (StatusCodes.Status500InternalServerError, "An unexpected error occurred.")
        };
        if (status >= 500) logger.LogError(exception, "Unhandled error for {Method} {Path}", context.Request.Method, context.Request.Path);
        context.Response.StatusCode = status;
        return await problems.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            // "error" mirrors detail for the n8n workflows, which read that property.
            ProblemDetails = { Status = status, Detail = message, Extensions = { ["error"] = message } }
        });
    }
}

public static class Paging
{
    public static (int Page, int Size) Check(int? page, int? pageSize) => page is < 1 or > 100_000 || pageSize is < 1 or > 100
        ? throw new BusinessRuleException("page must be 1–100000; pageSize must be 1–100.") : (page ?? 1, pageSize ?? 20);
}
