using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Kebab.Domain;
using Kebab.Infrastructure.Auth;
using Kebab.Infrastructure.Bus;

namespace Kebab.Infrastructure.BetterAuth;

/// <summary>
/// Auth plugin that verifies sessions against a Better Auth server (the
/// docker image in this repo). The kebab host still issues its own cookie.
/// </summary>
public sealed class BetterAuthPlugin : IAuthPlugin
{
    public string Id => "better-auth";

    public AuthPluginBinding Create(PluginContext context)
    {
        var url = context.Get("KEBAB_BETTER_AUTH_URL")
            ?? throw new InvalidOperationException(
                "Auth plugin 'better-auth' requires KEBAB_BETTER_AUTH_URL.");
        var client = new BetterAuthClient(url.TrimEnd('/'), context.Get("KEBAB_BETTER_AUTH_DEMO"));
        return new AuthPluginBinding { Verifier = client, Login = client };
    }
}

internal sealed class BetterAuthClient : IAuthVerifier, ICredentialLogin
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private readonly HttpClient _http;
    private readonly IReadOnlyList<DemoLogin> _demo;

    public BetterAuthClient(string baseUrl, string? demoJson, HttpMessageHandler? handler = null)
    {
        _http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        _http.BaseAddress = new Uri(baseUrl.EndsWith('/') ? baseUrl : baseUrl + "/");
        _http.Timeout = TimeSpan.FromSeconds(15);
        _demo = ParseDemo(demoJson);
    }

    public async Task<Result<Session, AuthError>> Verify(string bearer)
    {
        var presented = MachineTokens.Presented(bearer);
        if (string.IsNullOrEmpty(presented))
        {
            return Result<Session, AuthError>.Err(new AuthError.MissingToken());
        }

        return await SessionFromToken(presented);
    }

    public async Task<Result<Session, AuthError>> SignIn(string identifier, string password)
    {
        if (string.IsNullOrWhiteSpace(identifier) || string.IsNullOrWhiteSpace(password))
        {
            return Result<Session, AuthError>.Err(new AuthError.InvalidToken("Invalid email or password"));
        }

        using var response = await _http.PostAsync(
            "api/auth/sign-in/email",
            new StringContent(
                JsonSerializer.Serialize(new { email = identifier.Trim(), password }),
                Encoding.UTF8,
                "application/json"));
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            return Result<Session, AuthError>.Err(new AuthError.InvalidToken("Invalid email or password"));
        }

        using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);
        var token = ReadToken(document.RootElement, response);
        if (string.IsNullOrEmpty(token))
        {
            return Result<Session, AuthError>.Err(new AuthError.InvalidToken("Better Auth did not return a session token"));
        }

        var session = SessionFromUser(document.RootElement);
        return session is not null
            ? Result<Session, AuthError>.Ok(session)
            : await SessionFromToken(token);
    }

    public IReadOnlyList<DemoLogin> DemoLogins() => _demo;

    private async Task<Result<Session, AuthError>> SessionFromToken(string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "api/auth/get-session");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await _http.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode || string.IsNullOrWhiteSpace(body) || body == "null")
        {
            return Result<Session, AuthError>.Err(new AuthError.InvalidToken("Invalid session token"));
        }

        using var document = JsonDocument.Parse(body);
        var session = SessionFromUser(document.RootElement);
        return session is null
            ? Result<Session, AuthError>.Err(new AuthError.InvalidToken("Better Auth session had no user"))
            : Result<Session, AuthError>.Ok(session);
    }

    private static Session? SessionFromUser(JsonElement root)
    {
        var user = root;
        if (root.TryGetProperty("user", out var nested))
        {
            user = nested;
        }
        else if (root.TryGetProperty("session", out var wrapper)
                 && wrapper.ValueKind == JsonValueKind.Object
                 && wrapper.TryGetProperty("user", out nested))
        {
            user = nested;
        }

        if (user.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var uid = Str(user, "id") ?? Str(user, "userId");
        if (string.IsNullOrEmpty(uid))
        {
            return null;
        }

        var roleName = Str(user, "role") ?? "Reader";
        var role = Roles.Named(roleName) ?? Role.Reader;
        return new Session(uid, Str(user, "name"), [role], Str(user, "email"));
    }

    private static string? ReadToken(JsonElement root, HttpResponseMessage response)
    {
        foreach (var name in new[] { "token", "sessionToken", "session_token" })
        {
            if (root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String)
            {
                return value.GetString();
            }
        }

        if (response.Headers.TryGetValues("set-auth-token", out var headers))
        {
            return headers.FirstOrDefault();
        }

        if (response.Headers.TryGetValues("set-auth-jwt", out var jwt))
        {
            return jwt.FirstOrDefault();
        }

        return null;
    }

    private static IReadOnlyList<DemoLogin> ParseDemo(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        return JsonSerializer.Deserialize<List<DemoLogin>>(json, Json) ?? [];
    }

    private static string? Str(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
