using Kebab.Application;
using Kebab.Domain;
using Microsoft.AspNetCore.Mvc;

namespace Kebab.Api;

/// <summary>
/// The one place transport turns errors into HTTP: both controllers share
/// these maps, and storage details are logged rather than echoed to clients.
/// </summary>
internal static class Responses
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

    /// <summary>Log the backend detail; hand the client a generic body.</summary>
    public static IActionResult StorageFailure(this ControllerBase controller, ILogger logger, string detail)
    {
        logger.LogError("Storage failure: {Detail}", detail);
        return controller.Error(500, "Storage failure");
    }
}
