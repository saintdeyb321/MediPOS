using MediPOS.Application.Errors;
using MediPOS.SharedKernel;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MediPOS.Api.Errors;

public sealed class ApplicationExceptionHandler(IProblemDetailsService problemDetails, ILogger<ApplicationExceptionHandler> logger) : IExceptionHandler
{
    private static readonly object TraceKey = new();
    private static readonly Action<ILogger, string, string, Exception?> LogUnexpected = LoggerMessage.Define<string, string>(
        LogLevel.Error, new EventId(1, "UnexpectedFailure"), "Unexpected failure of type {ExceptionType}; trace {TraceId}.");

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var traceId = GetTraceId(httpContext);
        var failure = exception as ApplicationErrorException;
        var boundary = exception as HttpBoundaryException;
        if ((exception is DbUpdateException update ? update.InnerException : exception) is PostgresException
            { SqlState: PostgresErrorCodes.CheckViolation, ConstraintName: "ck_operational_branch_active" })
            boundary = new HttpBoundaryException(409, "access.branch_inactive");
        var status = boundary?.StatusCode ?? (failure?.Error.Category switch
        {
            ErrorCategory.Validation => StatusCodes.Status400BadRequest,
            ErrorCategory.Forbidden => StatusCodes.Status403Forbidden,
            ErrorCategory.NotFound => StatusCodes.Status404NotFound,
            ErrorCategory.Conflict => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status500InternalServerError,
        });
        if (status == StatusCodes.Status500InternalServerError)
        {
            OperationalTelemetry.UnexpectedFailure();
            try { LogUnexpected(logger, exception.GetType().Name, traceId, null); }
            catch (Exception) { /* A logger failure cannot replace the sanitized Problem Details response. */ }
        }
        var problem = new ProblemDetails
        {
            Status = status,
            Title = status == StatusCodes.Status500InternalServerError ? "An unexpected error occurred." : boundary is not null ? "Request could not be completed." : failure!.Error.Message,
        };
        problem.Extensions["code"] = status == StatusCodes.Status500InternalServerError ? "server.unexpected" : boundary?.Code ?? failure!.Error.Code;
        problem.Extensions["traceId"] = traceId;
        httpContext.Response.StatusCode = status;
        if (status == StatusCodes.Status429TooManyRequests && boundary?.RetryAfterSeconds is int seconds)
            httpContext.Response.Headers.RetryAfter = seconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (!await problemDetails.TryWriteAsync(new ProblemDetailsContext { HttpContext = httpContext, ProblemDetails = problem }).ConfigureAwait(false))
            await httpContext.Response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json", cancellationToken).ConfigureAwait(false);
        return true;
    }

    internal static string GetTraceId(HttpContext context)
    {
        if (context.Items.TryGetValue(TraceKey, out var existing) && existing is string trace)
            return trace;
        var created = ServerCorrelation.GetId();
        context.Items[TraceKey] = created;
        return created;
    }
}
