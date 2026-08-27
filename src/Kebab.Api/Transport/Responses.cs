using Kebab.Application;
using Kebab.Domain;
using Microsoft.AspNetCore.Mvc;

namespace Kebab.Api;

/// <summary>
/// The one place transport turns errors into HTTP: both controllers share
/// these maps, and storage details are logged rather than echoed to clients.
/// </summary>
internal static partial class Responses
{
    public static ObjectResult Error(this ControllerBase controller, int status, string error) =>
        controller.StatusCode(status, new ErrorBody(error));

    public static IActionResult MapDomain(this ControllerBase controller, DomainError error) =>
        error switch
        {
            DomainError.RevisionNotFound => controller.Error(404, error.Message),
            DomainError.NotPermitted => controller.Error(403, error.Message),
            DomainError.IllegalTransition => controller.Error(409, error.Message),
            _ => controller.Error(400, error.Message),
        };

    public static IActionResult MapWorkflow(this ControllerBase controller, WorkflowError error, ILogger logger) =>
        error switch
        {
            WorkflowError.ArticleNotFound or WorkflowError.ReviewNotFound => controller.Error(404, error.Message),
            WorkflowError.Domain domain => controller.MapDomain(domain.Inner),
            WorkflowError.Backend backend => controller.StorageFailure(logger, backend.Inner.Message),
            _ => controller.Error(400, error.Message),
        };

    /// <summary>
    /// Log the backend detail. Development echoes it so compose/sidecar misses
    /// are visible to ingest/polish; other environments keep the generic body.
    /// </summary>
    public static IActionResult StorageFailure(this ControllerBase controller, ILogger logger, string detail)
    {
        LogStorageFailure(logger, detail);
        var development = controller.HttpContext.RequestServices
            .GetService<IWebHostEnvironment>()
            ?.IsDevelopment() == true;
        return controller.Error(500, development ? $"Storage failure: {detail}" : "Storage failure");
    }

    public static IActionResult MapAuth(
        this ControllerBase controller,
        AuthError error,
        ILogger logger,
        string invalidMessage = "Invalid token")
    {
        switch (error)
        {
            case AuthError.Unavailable unavailable:
                LogAuthSidecarSilent(logger, unavailable.Message);
                return controller.Error(503, unavailable.Message);
            case AuthError.InvalidToken invalid:
                LogInvalidAuth(logger, invalidMessage, invalid.Detail);
                return controller.Error(401, invalidMessage);
            default:
                return controller.Error(401, error.Message);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Storage failure: {Detail}")]
    private static partial void LogStorageFailure(ILogger logger, string detail);

    [LoggerMessage(Level = LogLevel.Error, Message = "Auth sidecar did not reply: {Detail}")]
    private static partial void LogAuthSidecarSilent(ILogger logger, string detail);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Reason}: {Detail}")]
    private static partial void LogInvalidAuth(ILogger logger, string reason, string detail);
}
