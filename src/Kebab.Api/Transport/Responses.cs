using Kebab.Application;
using Kebab.Domain;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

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

    /// <summary>
    /// Log the backend detail. Development echoes it so compose/plugin misses
    /// (Azurite down, SqlClient stub, …) are visible to ingest/polish; other
    /// environments keep the generic body.
    /// </summary>
    public static IActionResult StorageFailure(this ControllerBase controller, ILogger logger, string detail)
    {
        logger.LogError("Storage failure: {Detail}", detail);
        var development = controller.HttpContext.RequestServices
            .GetService<IWebHostEnvironment>()
            ?.IsDevelopment() == true;
        return controller.Error(500, development ? $"Storage failure: {detail}" : "Storage failure");
    }
}
