using System.Text.Json;
using Kebab.Application;
using Kebab.Contract;
using Kebab.Domain;
using Kebab.Infrastructure.Auth;
using Kebab.Infrastructure.Bus;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;

namespace Kebab.Api;

[ApiController]
public sealed class MachineEndpoints(
    IngestService ingest,
    VerificationService verification,
    IConfiguration configuration,
    Registries registries,
    ILogger<MachineEndpoints> logger,
    IEnumerable<SidecarReadiness> sidecars) : ControllerBase
{
    private enum IngestBodyKind
    {
        MultipartZip,
        Zip,
        Json,
        Unsupported,
    }

    [HttpGet("/api/health")]
    public IActionResult Health()
    {
        if (sidecars.Any(sidecar => !sidecar.Ready))
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { status = "waiting_for_sidecars" });
        }

        return Ok(new { status = "ok" });
    }

    [HttpPost("/api/ingest")]
    [RequestSizeLimit(IngestLimits.MaxRequestBytes)]
    public async Task<IActionResult> Ingest()
    {
        var configured = configuration["KEBAB_INGEST_TOKEN"];
        if (string.IsNullOrEmpty(configured))
        {
            return this.Error(503, "Ingest is not configured");
        }

        var presented = MachineTokens.Presented(Request.Headers.Authorization);
        if (presented is null || !MachineTokens.Matches(configured, presented))
        {
            return this.Error(401, "Unauthorized");
        }

        // Cheap fast-fail on an honestly declared length; the bounded read
        // below is the real guard, since ContentLength may be null (chunked)
        // or a lie.
        if (Request.ContentLength is > IngestLimits.MaxRequestBytes)
        {
            return this.Error(413, $"Request body is too large: {Request.ContentLength} > {IngestLimits.MaxRequestBytes} bytes");
        }

        // Buffering the body is inherent here: a zip needs a seekable stream
        // (central directory at the end), and the cap bounds what we keep.
        var body = await ReadBodyBounded(Request, IngestLimits.MaxRequestBytes);
        if (body is null)
        {
            return this.Error(413, $"Request body is too large: > {IngestLimits.MaxRequestBytes} bytes");
        }

        var contentType = Request.ContentType ?? "";
        var kind = SniffBodyKind(contentType);
        JsonElement steps;
        Dictionary<string, byte[]> assets;
        switch (kind)
        {
            case IngestBodyKind.MultipartZip:
                {
                    var opened = await ReadMultipartZip(body, contentType);
                    if (opened.Capture is null)
                    {
                        return this.Error(opened.Status, opened.Error ?? "Malformed zip");
                    }

                    steps = opened.Capture.Steps;
                    assets = opened.Capture.Assets;
                    break;
                }

            case IngestBodyKind.Zip:
                {
                    var opened = ZipCapture.Open(body);
                    if (opened.Capture is null)
                    {
                        return this.Error(opened.Status, opened.Error ?? "Malformed zip");
                    }

                    steps = opened.Capture.Steps;
                    assets = opened.Capture.Assets;
                    break;
                }

            case IngestBodyKind.Json:
                try
                {
                    using (var document = JsonDocument.Parse(body))
                    {
                        steps = document.RootElement.Clone();
                    }

                    assets = [];
                }
                catch (JsonException)
                {
                    return this.Error(400, "Request body must be a valid steps.json or zip package");
                }

                break;

            default:
                return this.Error(400, "Request body must be a valid steps.json or zip package");
        }

        ArticleStepsJson capture;
        try
        {
            capture = StepsValidator.Validate(steps, registries);
        }
        catch (StepsValidationException error)
        {
            return this.Error(400, error.Message);
        }

        var outcome = await ingest.Ingest(new IngestRequest(
            capture,
            assets,
            RequireReferencedAssets: kind is IngestBodyKind.Zip or IngestBodyKind.MultipartZip));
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
    [JsonBody]
    public async Task<IActionResult> Publish(
        [FromBody] PublishBody body,
        [FromServices] WorkflowService workflow)
    {
        var configured = configuration["KEBAB_PUBLISH_TOKEN"];
        if (string.IsNullOrEmpty(configured))
        {
            return this.Error(503, "Publish is not configured");
        }

        var presented = MachineTokens.Presented(Request.Headers.Authorization);
        if (presented is null || !MachineTokens.Matches(configured, presented))
        {
            return this.Error(401, "Unauthorized");
        }

        var offence = Fields.TooLong("articleId", body.ArticleId, HumanLimits.MaxIdChars)
            ?? Fields.TooLong("revisionId", body.RevisionId, HumanLimits.MaxIdChars);
        if (offence is not null)
        {
            return this.Error(400, offence);
        }

        var session = new Session("docs-pipeline", "Docs pipeline", [Role.Admin]);
        var moved = await workflow.Drive(body.ArticleId, body.RevisionId, ArticleStatus.Published, session, true);
        if (!moved.IsOk)
        {
            return this.MapWorkflow(moved.Error!, logger);
        }

        return Ok(new { articleId = body.ArticleId, revisionId = body.RevisionId });
    }

    [HttpPost("/api/verification")]
    [RequestSizeLimit(IngestLimits.MaxVerificationBytes)]
    public async Task<IActionResult> Verification()
    {
        var configured = configuration["KEBAB_INGEST_TOKEN"];
        if (string.IsNullOrEmpty(configured))
        {
            return this.Error(503, "Ingest is not configured");
        }

        var presented = MachineTokens.Presented(Request.Headers.Authorization);
        if (presented is null || !MachineTokens.Matches(configured, presented))
        {
            return this.Error(401, "Unauthorized");
        }

        if (Request.ContentLength is > IngestLimits.MaxVerificationBytes)
        {
            return this.Error(413, "Verification body is too large");
        }

        var body = await ReadBodyBounded(Request, IngestLimits.MaxVerificationBytes);
        if (body is null)
        {
            return this.Error(413, "Verification body is too large");
        }

        JsonElement report;
        try
        {
            using var document = JsonDocument.Parse(body);
            report = document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return this.Error(400, "verification report must be an object");
        }

        var parsed = VerificationReports.Parse(report);
        if (!parsed.IsOk)
        {
            return this.Error(400, parsed.Error!);
        }

        var recorded = await verification.Record(parsed.Value!);
        if (!recorded.IsOk)
        {
            return this.StorageFailure(logger, recorded.Error!.Message);
        }

        return Ok(new { recorded = recorded.Value });
    }

    private static IngestBodyKind SniffBodyKind(string contentType)
    {
        if (contentType.Contains("multipart/form-data", StringComparison.OrdinalIgnoreCase))
        {
            return IngestBodyKind.MultipartZip;
        }

        if (contentType.Contains("zip", StringComparison.OrdinalIgnoreCase))
        {
            return IngestBodyKind.Zip;
        }

        if (contentType.Contains("application/json", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrEmpty(contentType))
        {
            return IngestBodyKind.Json;
        }

        return IngestBodyKind.Unsupported;
    }

    /// <summary>
    /// Reads the whole body while enforcing the cap DURING the copy. Returns
    /// null once the source exceeds the limit. HttpRequest.ContentLength is
    /// never trusted: null means unknown, not small.
    /// </summary>
    private static async Task<byte[]?> ReadBodyBounded(HttpRequest request, long limit)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        long total = 0;
        int read;
        while ((read = await request.Body.ReadAsync(chunk)) > 0)
        {
            total += read;
            if (total > limit)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    private static async Task<(ZipCapture? Capture, string? Error, int Status)> ReadMultipartZip(
        byte[] body,
        string contentType)
    {
        var media = MediaTypeHeaderValue.Parse(contentType);
        var boundary = media.Boundary.HasValue ? HeaderUtilities.RemoveQuotes(media.Boundary).Value : null;
        if (string.IsNullOrEmpty(boundary))
        {
            return (null, "Request body must be a valid steps.json or zip package", 400);
        }

        var reader = new MultipartReader(boundary, new MemoryStream(body));
        var section = await reader.ReadNextSectionAsync();
        while (section is not null)
        {
            var disposition = ContentDispositionHeaderValue.Parse(section.ContentDisposition);
            if (disposition.DispositionType.Equals("form-data", StringComparison.OrdinalIgnoreCase)
                && (!string.IsNullOrEmpty(disposition.FileName.Value) || !string.IsNullOrEmpty(disposition.Name.Value)))
            {
                // Buffering the section is inherent to zip parsing (seekable
                // stream); its size is already bounded by the request cap.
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
            IngestError.AssetsMissing missing => this.Error(400, missing.Message),
            IngestError.SlugConflict conflict => this.Error(409, conflict.Message),
            IngestError.Domain domain => this.Error(409, domain.Message),
            IngestError.Port port when port.Inner is PortError.SlugConflict => this.Error(409, port.Message),
            _ => this.StorageFailure(logger, error.Message),
        };
}

public sealed record PublishBody(string ArticleId, string RevisionId);
