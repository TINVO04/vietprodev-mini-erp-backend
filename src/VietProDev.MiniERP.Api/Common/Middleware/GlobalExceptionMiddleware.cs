using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using VietProDev.MiniERP.Api.Common.Responses;
using VietProDev.MiniERP.Api.Common.Exceptions;

namespace VietProDev.MiniERP.Api.Common.Middleware;

public sealed class GlobalExceptionMiddleware(
    RequestDelegate next,
    ILogger<GlobalExceptionMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (ValidationException exception)
        {
            var errors = exception.Errors
                .GroupBy(error => error.PropertyName)
                .ToDictionary(
                    group => group.Key,
                    group => group.Select(error => error.ErrorMessage).Distinct().ToArray());

            await WriteResponseAsync(
                context,
                StatusCodes.Status400BadRequest,
                "One or more validation errors occurred.",
                errors);
        }
        catch (NotFoundException exception)
        {
            await WriteResponseAsync(
                context,
                StatusCodes.Status404NotFound,
                exception.Message);
        }
        catch (ConflictException exception)
        {
            await WriteResponseAsync(
                context,
                StatusCodes.Status409Conflict,
                exception.Message,
                exception.Errors);
        }
        catch (UnauthorizedException exception)
        {
            await WriteResponseAsync(
                context,
                StatusCodes.Status401Unauthorized,
                exception.Message);
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "An unhandled exception occurred while processing {Method} {Path}.",
                context.Request.Method,
                context.Request.Path);

            await WriteResponseAsync(
                context,
                StatusCodes.Status500InternalServerError,
                "An unexpected error occurred.");
        }
    }

    private static async Task WriteResponseAsync(
        HttpContext context,
        int statusCode,
        string message,
        IReadOnlyDictionary<string, string[]>? errors = null)
    {
        if (context.Response.HasStarted)
        {
            return;
        }

        context.Response.Clear();
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json";

        var response = ApiResponse.FailureResult(message, errors);
        await context.Response.WriteAsJsonAsync(
            response,
            cancellationToken: context.RequestAborted);
    }
}
