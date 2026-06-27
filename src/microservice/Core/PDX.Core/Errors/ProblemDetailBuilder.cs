using System.Diagnostics;
using System.Net;
using FluentValidation;

namespace PDX.Core.Errors;

public static class ProblemDetailBuilder
{
    public static ProblemDetail FromException(Exception exception) => exception switch
    {
        AppException ae => new ProblemDetail
        {
            Title = ae.Message,
            StatusCode = ae.StatusCode,
            ErrorCode = ae.ErrorCode,
            Errors = ae.Errors,
            TraceId = TraceId(),
        },
        ValidationException ve => new ProblemDetail
        {
            Title = "One or more validation errors occurred.",
            StatusCode = HttpStatusCode.BadRequest,
            ErrorCode = "VALIDATION_ERROR",
            Errors = ToProblemResults(ve),
            TraceId = TraceId(),
        },
        ArgumentException ae => new ProblemDetail
        {
            Title = ae.Message,
            StatusCode = HttpStatusCode.BadRequest,
            ErrorCode = "INVALID_ARGUMENT",
            TraceId = TraceId(),
        },
        _ => new ProblemDetail
        {
            Title = "An unexpected error occurred.",
            StatusCode = HttpStatusCode.InternalServerError,
            ErrorCode = "INTERNAL_ERROR",
            TraceId = TraceId(),
        },
    };

    private static ProblemResults ToProblemResults(ValidationException exception)
    {
        var results = new ProblemResults();
        foreach (var failure in exception.Errors)
        {
            var key = ToCamelCase(failure.PropertyName);
            if (!results.ContainsKey(key))
                results[key] = new ProblemResult { ErrorCode = failure.ErrorCode, ErrorMessage = failure.ErrorMessage };
        }
        return results;
    }

    private static string ToCamelCase(string name)
        => string.IsNullOrEmpty(name) || char.IsLower(name[0]) ? name : char.ToLowerInvariant(name[0]) + name[1..];

    private static string? TraceId() => Activity.Current?.Id ?? Activity.Current?.TraceId.ToString();
}
