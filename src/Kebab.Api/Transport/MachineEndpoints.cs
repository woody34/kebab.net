using System.Text.Json;
using Kebab.Application;
using Kebab.Contract;
using Kebab.Domain;
using Kebab.Infrastructure.Auth;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;

namespace Kebab.Api;

[ApiController]
public sealed class MachineEndpoints(
    IngestService ingest,
    VerificationService verification,
    IConfiguration configuration,
    Registries registries) : ControllerBase
{
    [HttpGet("/api/health")]
    public IActionResult Health() => Ok(new { status = "ok" });

    [HttpPost("/api/ingest")]
    public async Task<IActionResult> Ingest()
    {
        var configured = configuration["KEBAB_INGEST_TOKEN"];
        if (string.IsNullOrEmpty(configured))
        {
            return Status(503, "Ingest is not configured");
        }

        var presented = MachineTokens.Presented(Request.Headers.Authorization);
        if (presented is null || !MachineTokens.Matches(configured, presented))
        {
            return Status(401, "Unauthorized");
        }

        if (Request.ContentLength is > IngestLimits.MaxRequestBytes)
        {
            return Status(413, $"Request body is too large: {Request.ContentLength} > {IngestLimits.MaxRequestBytes} bytes");
        }

        using var body = new MemoryStream();
        await Request.Body.CopyToAsync(body);
        if (body.Length > IngestLimits.MaxRequestBytes)
        {
            return Status(413, $"Request body is too large: {body.Length} > {IngestLimits.MaxRequestBytes} bytes");
        }

        var contentType = Request.ContentType ?? "";
        JsonElement steps;
        Dictionary<string, byte[]> assets;
        if (contentType.Contains("multipart/form-data", StringComparison.OrdinalIgnoreCase))
        {
            var opened = await ReadMultipartZip(body, contentType);
            if (opened.Capture is null)
            {
                return Status(opened.Status, opened.Error ?? "Malformed zip");
            }

            steps = opened.Capture.Steps;
            assets = opened.Capture.Assets;
        }
        else if (contentType.Contains("zip", StringComparison.OrdinalIgnoreCase))
        {
            var opened = ZipCapture.Open(body.ToArray());
            if (opened.Capture is null)
            {
                return Status(opened.Status, opened.Error ?? "Malformed zip");
            }

            steps = opened.Capture.Steps;
            assets = opened.Capture.Assets;
        }
        else if (contentType.Contains("application/json", StringComparison.OrdinalIgnoreCase)
                 || string.IsNullOrEmpty(contentType))
        {
            try
            {
                using var document = JsonDocument.Parse(body.ToArray());
                steps = document.RootElement.Clone();
                assets = [];
            }
            catch
            {
                return Status(400, "Request body must be a valid steps.json or zip package");
            }
        }
        else
        {
            return Status(400, "Request body must be a valid steps.json or zip package");
        }

        ArticleStepsJson capture;
        try
        {
            capture = StepsValidator.Validate(steps, registries);
        }
        catch (StepsValidationError error)
        {
            return Status(400, error.ErrorMessage);
        }

        var outcome = await ingest.Ingest(new IngestRequest(
            capture,
            assets,
            RequireReferencedAssets: contentType.Contains("zip", StringComparison.OrdinalIgnoreCase)
                || contentType.Contains("multipart/form-data", StringComparison.OrdinalIgnoreCase)));
        if (!outcome.IsOk)
        {
            return MapIngest(outcome.Error!);
        }

        var written = outcome.Value!;
        var payload = new
        {
            articleId = written.ArticleId,
            slug = written.Slug,
            revisionId = written.RevisionId,
            created = written.Created,
            deduped = written.Deduped,
            noChange = written.NoChange,
            unresolvedRelatedSlugs = written.UnresolvedRelatedSlugs,
        };
        return written.Created ? StatusCode(201, payload) : Ok(payload);
    }

    [HttpPost("/api/publish")]
    public async Task<IActionResult> Publish(
        [FromBody] PublishBody body,
        [FromServices] WorkflowService workflow)
    {
        var configured = configuration["KEBAB_PUBLISH_TOKEN"];
        if (string.IsNullOrEmpty(configured))
        {
            return Status(503, "Publish is not configured");
        }

        var presented = MachineTokens.Presented(Request.Headers.Authorization);
        if (presented is null || !MachineTokens.Matches(configured, presented))
        {
            return Status(401, "Unauthorized");
        }

        var ingestToken = configuration["KEBAB_INGEST_TOKEN"];
        if (ingestToken is not null && MachineTokens.Matches(ingestToken, presented) && ingestToken != configured)
        {
            return Status(401, "Unauthorized");
        }

        var session = new Domain.Session("docs-pipeline", "Docs pipeline", [Domain.Role.Admin]);
        var moved = await workflow.Drive(body.ArticleId, body.RevisionId, Domain.ArticleStatus.Published, session, true);
        if (!moved.IsOk)
        {
            return MapDomain(moved.Error!);
        }

        return Ok(new { articleId = body.ArticleId, revisionId = body.RevisionId });
    }

    [HttpPost("/api/verification")]
    public async Task<IActionResult> Verification()
    {
        var configured = configuration["KEBAB_INGEST_TOKEN"];
        if (string.IsNullOrEmpty(configured))
        {
            return Status(503, "Ingest is not configured");
        }

        var presented = MachineTokens.Presented(Request.Headers.Authorization);
        if (presented is null || !MachineTokens.Matches(configured, presented))
        {
            return Status(401, "Unauthorized");
        }

        if (Request.ContentLength is > IngestLimits.MaxVerificationBytes)
        {
            return Status(413, "Verification body is too large");
        }

        using var body = new MemoryStream();
        await Request.Body.CopyToAsync(body);
        if (body.Length > IngestLimits.MaxVerificationBytes)
        {
            return Status(413, "Verification body is too large");
        }

        JsonElement report;
        try
        {
            using var document = JsonDocument.Parse(body.ToArray());
            report = document.RootElement.Clone();
        }
        catch
        {
            return Status(400, "verification report must be an object");
        }

        var parsed = VerificationReports.Parse(report);
        if (!parsed.IsOk)
        {
            return Status(400, parsed.Error!);
        }

        var recorded = await verification.Record(parsed.Value!);
        if (!recorded.IsOk)
        {
            return Status(500, recorded.Error!.Message);
        }

        return Ok(new { recorded = recorded.Value });
    }

    private static async Task<(ZipCapture? Capture, string? Error, int Status)> ReadMultipartZip(
        MemoryStream body,
        string contentType)
    {
        var media = MediaTypeHeaderValue.Parse(contentType);
        var boundary = media.Boundary.HasValue ? HeaderUtilities.RemoveQuotes(media.Boundary).Value : null;
        if (string.IsNullOrEmpty(boundary))
        {
            return (null, "Request body must be a valid steps.json or zip package", 400);
        }

        body.Position = 0;
        var reader = new MultipartReader(boundary, body);
        var section = await reader.ReadNextSectionAsync();
        while (section is not null)
        {
            var disposition = ContentDispositionHeaderValue.Parse(section.ContentDisposition);
            if (disposition.DispositionType.Equals("form-data", StringComparison.OrdinalIgnoreCase)
                && (!string.IsNullOrEmpty(disposition.FileName.Value) || !string.IsNullOrEmpty(disposition.Name.Value)))
            {
                using var file = new MemoryStream();
                await section.Body.CopyToAsync(file);
                return ZipCapture.Open(file.ToArray());
            }

            section = await reader.ReadNextSectionAsync();
        }

        return (null, "Request body must be a valid steps.json or zip package", 400);
    }

    private IActionResult MapIngest(IngestError error) =>
        error switch
        {
            IngestError.AssetsMissing missing => Status(400, missing.Message),
            IngestError.SlugConflict conflict => Status(409, conflict.Message),
            IngestError.Domain domain => Status(409, domain.Message),
            IngestError.Port port when port.Inner is Domain.PortError.SlugConflict => Status(409, port.Message),
            _ => Status(500, error.Message),
        };

    private IActionResult MapDomain(Domain.DomainError error) =>
        error switch
        {
            Domain.DomainError.RevisionNotFound => Status(404, error.Message),
            Domain.DomainError.NotPermitted => Status(403, error.Message),
            Domain.DomainError.IllegalTransition => Status(409, error.Message),
            _ => Status(400, error.Message),
        };

    private ObjectResult Status(int status, string error) =>
        StatusCode(status, new ErrorBody(error));
}

public sealed record PublishBody(string ArticleId, string RevisionId);
