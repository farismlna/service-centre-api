using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ServiceCentre.Application.Common;
using ServiceCentre.Domain.Common;
using ServiceCentre.Infrastructure.Persistence;

namespace ServiceCentre.Api.Infrastructure;

// Turns every exception that escapes a controller into an RFC 9457 ProblemDetails response,
// so clients always get the same JSON error shape instead of an HTML page or a stack trace.
public sealed class GlobalExceptionHandler(
    IProblemDetailsService problemDetailsService,
    IHostEnvironment environment,
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken ct)
    {
        // A service found invalid input that needs the database to check (e.g. "is this user a
        // technician?"): answer with the same 400 + errors shape as the request validators.
        if (exception is ValidationException validation)
        {
            var errors = validation.Errors
                .GroupBy(e => e.PropertyName)
                .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray());
            httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
            return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
            {
                HttpContext = httpContext,
                ProblemDetails = new HttpValidationProblemDetails(errors)
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "One or more validation errors occurred.",
                },
                Exception = exception,
            });
        }

        var (status, title, code) = Map(exception);

        if (status == StatusCodes.Status500InternalServerError)
        {
            logger.LogError(exception, "Unhandled exception for {Method} {Path}", httpContext.Request.Method, httpContext.Request.Path);
        }

        var problem = new ProblemDetails
        {
            Status = status,
            Title = title,
            // Business-rule messages are written for users; unexpected errors stay hidden outside Development.
            Detail = status == StatusCodes.Status500InternalServerError && !environment.IsDevelopment() ? null : exception.Message,
        };
        if (code is not null)
        {
            problem.Extensions["code"] = code;
        }

        httpContext.Response.StatusCode = status;
        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = exception,
        });
    }

    private static (int Status, string Title, string? Code) Map(Exception exception) => exception switch
    {
        DomainException d when d.Code.EndsWith("_not_found", StringComparison.Ordinal)
            => (StatusCodes.Status404NotFound, "Not found", d.Code),
        DomainException d => (StatusCodes.Status409Conflict, "Business rule violated", d.Code),
        NotFoundException => (StatusCodes.Status404NotFound, "Not found", null),
        ForbiddenException => (StatusCodes.Status403Forbidden, "Forbidden", null),
        UnauthorizedAccessException => (StatusCodes.Status401Unauthorized, "Unauthorized", null),
        DbUpdateConcurrencyException => (StatusCodes.Status409Conflict, "Concurrent update", "stock.concurrency_conflict"),
        DbUpdateException db when db.IsUniqueViolation()
            => (StatusCodes.Status409Conflict, "Duplicate value", "resource.duplicate"),
        ArgumentException => (StatusCodes.Status400BadRequest, "Bad request", null),
        BadHttpRequestException bad => (bad.StatusCode, "Bad request", null),
        _ => (StatusCodes.Status500InternalServerError, "An unexpected error occurred", null),
    };
}
