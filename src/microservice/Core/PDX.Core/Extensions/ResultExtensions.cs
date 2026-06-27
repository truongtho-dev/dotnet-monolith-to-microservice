using System.Diagnostics;
using PDX.Core.Errors;
using PDX.Core.Results;

// Placed in the MVC namespace (like the DI registration extensions sit in Microsoft.Extensions.
// DependencyInjection) so controllers need no extra using — they already import Microsoft.AspNetCore.Mvc.
namespace Microsoft.AspNetCore.Mvc;

// Maps the Result railway to HTTP, as extension methods rather than a base controller: a controller
// derives from the plain ControllerBase and just calls `result.Send()` / `result.Created()`. On failure
// the first error becomes a ProblemDetail whose status is the error's own StatusCode (no per-controller
// MapErrorToStatus). Deliberate business errors thrown as AppException are handled separately by the
// GlobalExceptionHandler; this only covers the returned-Result path.
public static class ResultExtensions
{
    // Success -> 200 OK + value; failure -> ProblemDetail.
    public static ActionResult Send<T>(this Result<T> result)
        => result.IsSuccess ? new OkObjectResult(result.Value) : Problem(result);

    // Success -> 201 Created + value; failure -> ProblemDetail.
    public static ActionResult Created<T>(this Result<T> result)
        => result.IsSuccess ? new CreatedResult(string.Empty, result.Value) : Problem(result);

    // Non-generic (no payload): success -> 204 No Content; failure -> ProblemDetail.
    public static ActionResult Send(this Result result)
        => result.IsSuccess ? new NoContentResult() : Problem(result);

    private static ActionResult Problem(Result result)
    {
        var error = result.Errors.Count > 0 ? result.Errors[0] : new Error("UNKNOWN", "Unknown error.");
        var problem = new ProblemDetail
        {
            Title = error.Message,
            StatusCode = error.StatusCode,
            ErrorCode = error.Code,
            TraceId = Activity.Current?.Id ?? Activity.Current?.TraceId.ToString(),
        };
        return new ObjectResult(problem) { StatusCode = (int)error.StatusCode };
    }
}
