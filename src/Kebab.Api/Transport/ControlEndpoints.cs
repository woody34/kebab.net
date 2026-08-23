using Kebab.Domain;
using Kebab.Infrastructure.Auth;
using Microsoft.AspNetCore.Mvc;

namespace Kebab.Api;

[ApiController]
public sealed class ControlEndpoints(
    IAppearanceRepository appearance,
    IAssetStore assets,
    IAuthVerifier auth,
    SessionTickets tickets,
    TenantConfig tenant,
    ILogger<ControlEndpoints> logger) : ControllerBase
{
    [HttpGet("/api/control/appearance")]
    public async Task<IActionResult> Load()
    {
        var (session, failure) = await RequireRoot();
        if (failure is not null)
        {
            return failure;
        }

        _ = session;
        var loaded = await appearance.Load();
        if (!loaded.IsOk)
        {
            return this.StorageFailure(logger, loaded.Error!.Message);
        }

        var overlay = loaded.Value ?? SiteAppearance.Empty;
        return Ok(new AppearanceEditorDto(overlay, Branding.Resolve(tenant, overlay, assets)));
    }

    [HttpPut("/api/control/appearance")]
    public async Task<IActionResult> Save([FromBody] SiteAppearance body)
    {
        var (_, failure) = await RequireRoot();
        if (failure is not null)
        {
            return failure;
        }

        var saved = await appearance.Save(SiteAppearance.Normalized(body));
        if (!saved.IsOk)
        {
            return this.StorageFailure(logger, saved.Error!.Message);
        }

        return Ok(new AppearanceEditorDto(saved.Value!, Branding.Resolve(tenant, saved.Value!, assets)));
    }

    [HttpPost("/api/control/logo")]
    [RequestSizeLimit(HumanLimits.MaxPhotoBytes)]
    public async Task<IActionResult> SaveLogo()
    {
        var (_, failure) = await RequireRoot();
        if (failure is not null)
        {
            return failure;
        }

        if (!Request.HasFormContentType)
        {
            return this.Error(400, "Logo is required");
        }

        var form = await Request.ReadFormAsync();
        var file = form.Files.FirstOrDefault();
        if (file is null || file.Length == 0)
        {
            return this.Error(400, "Logo is required");
        }

        if (file.Length > HumanLimits.MaxPhotoBytes)
        {
            return this.Error(413, "Logo is too large");
        }

        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (extension is not (".png" or ".jpg" or ".jpeg" or ".webp" or ".svg"))
        {
            return this.Error(400, "Logo must be png, jpeg, webp, or svg");
        }

        await using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer);
        var key = $"branding/logo{extension}";
        var stored = await assets.Put(key, buffer.ToArray());
        if (!stored.IsOk)
        {
            return this.StorageFailure(logger, stored.Error!.Message);
        }

        var loaded = await appearance.Load();
        if (!loaded.IsOk)
        {
            return this.StorageFailure(logger, loaded.Error!.Message);
        }

        var overlay = loaded.Value ?? SiteAppearance.Empty;
        overlay.LogoObjectKey = key;
        var saved = await appearance.Save(overlay);
        if (!saved.IsOk)
        {
            return this.StorageFailure(logger, saved.Error!.Message);
        }

        return Ok(new AppearanceEditorDto(saved.Value!, Branding.Resolve(tenant, saved.Value!, assets)));
    }

    private async Task<(Session? Session, IActionResult? Failure)> RequireRoot()
    {
        var header = MachineTokens.Presented(Request.Headers.Authorization.ToString());
        Result<Session, AuthError> verified;
        if (!string.IsNullOrEmpty(header))
        {
            verified = await auth.Verify(header);
        }
        else if (Request.Cookies.TryGetValue(SessionTickets.CookieName, out var ticket)
                 && !string.IsNullOrEmpty(ticket))
        {
            verified = tickets.Read(ticket);
        }
        else
        {
            verified = Result<Session, AuthError>.Err(new AuthError.MissingToken());
        }

        if (!verified.IsOk)
        {
            if (verified.Error is AuthError.InvalidToken invalid)
            {
                logger.LogWarning("Token verification failed: {Detail}", invalid.Detail);
                return (null, this.Error(401, "Invalid token"));
            }

            return (null, this.Error(401, verified.Error!.Message));
        }

        var session = verified.Value!;
        if (!session.MayControl())
        {
            return (null, this.Error(403, "Forbidden"));
        }

        return (session, null);
    }
}
