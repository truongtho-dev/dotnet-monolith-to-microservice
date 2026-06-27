using System.Net;
using System.Text.Json;

namespace PDX.Api.Common;

public sealed class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;

    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            var status = ex switch
            {
                NotFoundException => HttpStatusCode.NotFound,
                InsufficientInventoryException => HttpStatusCode.Conflict,
                PaymentDeclinedException => HttpStatusCode.PaymentRequired,
                InvalidBookingStateException => HttpStatusCode.Conflict,
                ArgumentException => HttpStatusCode.BadRequest,
                _ => HttpStatusCode.InternalServerError
            };

            if (status == HttpStatusCode.InternalServerError)
                _logger.LogError(ex, "Unhandled error");

            context.Response.StatusCode = (int)status;
            context.Response.ContentType = "application/json";
            var body = JsonSerializer.Serialize(new
            {
                status = (int)status,
                error = ex.GetType().Name,
                message = ex.Message
            });
            await context.Response.WriteAsync(body);
        }
    }
}
