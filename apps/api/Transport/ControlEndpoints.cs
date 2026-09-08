using Kebab.Domain;
using Kebab.Infrastructure.Auth;
using Microsoft.AspNetCore.Mvc;

namespace Kebab.Api;

[ApiController]
public sealed class ControlEndpoints(
    IAppearanceRepository appearance,
    IAssetStore assets,
    IAuthVerifier auth,
    CookieSessions cookies,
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

    /// <summary>
    /// A merge patch, not a replace. The Control page edits four tabs of one
    /// overlay, so a whole-record save from one tab reverted whatever another
    /// operator had just changed on a different one.
    /// </summary>
    [HttpPatch("/api/control/appearance")]
    [MergePatchBody]
    public async Task<IActionResult> Patch([FromBody] AppearancePatchBody body)
    {
        var (_, failure) = await RequireRoot();
        if (failure is not null)
        {
            return failure;
        }

        var loaded = await appearance.Load();
        if (!loaded.IsOk)
        {
            return this.StorageFailure(logger, loaded.Error!.Message);
        }

        var saved = await appearance.Save(body.Onto(loaded.Value ?? SiteAppearance.Empty));
        if (!saved.IsOk)
        {
            return this.StorageFailure(logger, saved.Error!.Message);
        }

        return Ok(new AppearanceEditorDto(saved.Value!, Branding.Resolve(tenant, saved.Value!, assets)));
    }

    [HttpPost("/api/control/logo")]
    [RequestSizeLimit(HumanLimits.MaxPhotoBytes)]
    public async Task<IActionResult> SaveLogo(CancellationToken cancellation)
    {
        var (_, failure) = await RequireRoot();
        if (failure is not null)
        {
            return failure;
        }

        var upload = await UploadedImages.Read(Request, this, UploadKind.Logo, cancellation);
        if (upload.Failure is not null)
        {
            return upload.Failure;
        }

        var key = $"branding/logo{upload.Extension}";
        var stored = await assets.Put(key, upload.Bytes!, cancellation);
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
            verified = await cookies.Resolve(ticket);
        }
        else
        {
            verified = Result<Session, AuthError>.Err(new AuthError.MissingToken());
        }

        if (!verified.IsOk)
        {
            return (null, this.MapAuth(verified.Error!, logger));
        }

        var session = verified.Value!;
        if (!session.MayControl())
        {
            return (null, this.Error(403, "Forbidden"));
        }

        return (session, null);
    }
}
