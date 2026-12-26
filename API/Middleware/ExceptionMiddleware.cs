using System.Net;
using System.Security.Authentication;
using System.Text.Json;
using API.Errors;
using Core.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace API.Middleware;

public class ExceptionMiddleware(IHostEnvironment env, RequestDelegate next, ILogger<ExceptionMiddleware> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // The browser went away, nobody is waiting for an answer
        }
        catch (Exception ex) when (!context.Response.HasStarted)
        {
            await HandleExceptionAsync(context, ex);
        }
    }

    private Task HandleExceptionAsync(HttpContext context, Exception ex)
    {
        var response = ex switch
        {
            BusinessRuleException => new ApiErrorResponse((int)HttpStatusCode.BadRequest, ex.Message, null),
            AuthenticationException => new ApiErrorResponse((int)HttpStatusCode.Unauthorized, "Please log in again", null),
            DbUpdateConcurrencyException => new ApiErrorResponse((int)HttpStatusCode.Conflict,
                "This was changed by someone else, please reload and try again", null),
            _ => UnexpectedError(ex)
        };

        if (response.StatusCode >= 500 || ex is DbUpdateConcurrencyException)
        {
            logger.LogError(ex, "{Method} {Path} failed", context.Request.Method, context.Request.Path);
        }

        context.Response.ContentType = "application/json";
        context.Response.StatusCode = response.StatusCode;

        return context.Response.WriteAsync(JsonSerializer.Serialize(response, JsonOptions));
    }

    // Exception details can contain connection strings or SQL, so only developers see them
    private ApiErrorResponse UnexpectedError(Exception ex)
    {
        return env.IsDevelopment()
            ? new ApiErrorResponse(500, ex.Message, ex.StackTrace)
            : new ApiErrorResponse(500, "Internal server error", null);
    }
}
