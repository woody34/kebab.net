using Microsoft.AspNetCore.Diagnostics;

namespace Kebab.Api;

/// <summary>
/// Unhandled exceptions become a generic JSON error. Cancellation from a
/// dropped client is not an application failure and is left unanswered.
/// </summary>
internal static partial class ExceptionHandling
{
    public static void Configure(IApplicationBuilder app)
    {
        app.Run(async context =>
        {
            if (context.RequestAborted.IsCancellationRequested || context.Response.HasStarted)
            {
                return;
            }

            var error = context.Features.Get<IExceptionHandlerPathFeature>()?.Error;
            if (error is OperationCanceledException)
            {
                return;
            }

            var logger = context.RequestServices
                .GetRequiredService<ILoggerFactory>()
                .CreateLogger("Kebab.Api");
            LogUnhandled(logger, error);

            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsJsonAsync(new ErrorBody("Something went wrong"));
        });
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled exception")]
    private static partial void LogUnhandled(ILogger logger, Exception? exception);
}
