using System.Net;
using System.Net.Http.Json;
using Kebab.Domain;
using Kebab.Infrastructure.Bus;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Kebab.Api.Tests;

/// <summary>
/// F02. The login path ran no limit of its own, and Better Auth's built-in one
/// covers its HTTP surface rather than the server-side calls the sidecar makes,
/// so nothing bounded either guessing or the hashing it costs.
/// </summary>
public sealed class LoginThrottleTests
{
    private const string Reader = "rhea@kebab.local";

    [Fact]
    public async Task Past_the_threshold_the_endpoint_refuses_with_a_wait()
    {
        using var factory = Throttled(maxFailures: 3);
        var client = factory.CreateClient();

        for (var attempt = 0; attempt < 3; attempt += 1)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await Attempt(client, "wrong")).StatusCode);
        }

        var refused = await Attempt(client, "wrong");
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.True(refused.Headers.TryGetValues("Retry-After", out var retry), "No Retry-After");
        Assert.True(int.Parse(Assert.Single(retry!), CultureInfo.InvariantCulture) > 0);
    }

    [Fact]
    public async Task A_refusal_costs_no_password_check()
    {
        using var factory = Throttled(maxFailures: 2);
        var client = factory.CreateClient();
        await Attempt(client, "wrong");
        await Attempt(client, "wrong");

        var counted = factory.Services.GetRequiredService<CountingLogin>();
        var before = counted.Checks;
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Attempt(client, "wrong")).StatusCode);

        // The point of the limit is the work, not only the guessing: a refusal
        // that still hashed would leave the cost an anonymous caller can ask
        // for exactly where it was.
        Assert.Equal(before, counted.Checks);
    }

    [Fact]
    public async Task The_right_password_is_still_refused_inside_a_lockout()
    {
        using var factory = Throttled(maxFailures: 2);
        var client = factory.CreateClient();
        await Attempt(client, "wrong");
        await Attempt(client, "wrong");

        // Answering a correct password differently would make the limit itself
        // an oracle: trip it deliberately, then read which accounts respond.
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Attempt(client, "reader")).StatusCode);
    }

    [Fact]
    public async Task A_success_inside_the_window_forgets_the_earlier_failures()
    {
        using var factory = Throttled(maxFailures: 3);
        var client = factory.CreateClient();
        await Attempt(client, "wrong");
        await Attempt(client, "wrong");
        Assert.Equal(HttpStatusCode.OK, (await Attempt(client, "reader")).StatusCode);

        // Someone who mistypes twice and then gets it right starts clean.
        Assert.Equal(HttpStatusCode.Unauthorized, (await Attempt(client, "wrong")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Attempt(client, "wrong")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Attempt(client, "reader")).StatusCode);
    }

    [Fact]
    public async Task The_count_is_shared_state_not_one_budget_per_instance()
    {
        // Two hosts over one bus is the shape of two replicas over one data
        // store. An in-process counter would give each its own budget, and an
        // attacker the sum of them.
        var policy = new LoginThrottlePolicy(3, TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(15));
        var shared = new LocalLoginThrottle();
        using var first = new SharedThrottleFactory(policy, shared);
        using var second = new SharedThrottleFactory(policy, shared);

        var one = first.CreateClient();
        var two = second.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Attempt(one, "wrong")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Attempt(one, "wrong")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Attempt(two, "wrong")).StatusCode);

        // The fourth attempt anywhere is over the limit for the account.
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Attempt(two, "wrong")).StatusCode);
    }

    [Fact]
    public async Task A_spoofed_forwarding_header_does_not_buy_a_fresh_budget()
    {
        using var factory = Throttled(maxFailures: 3);
        var client = factory.CreateClient();
        for (var attempt = 0; attempt < 3; attempt += 1)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
            {
                Content = JsonContent.Create(new { email = Reader, password = "wrong" }),
            };
            // A new address every time. No proxy is trusted here, so this is
            // inert and the account subject catches it regardless.
            request.Headers.Add("X-Forwarded-For", $"203.0.113.{attempt}");
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(request)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await Attempt(client, "wrong")).StatusCode);
    }

    private static Task<HttpResponseMessage> Attempt(HttpClient client, string password) =>
        client.PostAsJsonAsync("/api/auth/login", new { email = Reader, password });

    private static ThrottledFactory Throttled(int maxFailures) => new(maxFailures);

    /// <summary>Counts how often a password actually reached the verifier.</summary>
    internal sealed class CountingLogin(ICredentialLogin inner) : IAuthVerifier, ICredentialLogin
    {
        private int _checks;

        public int Checks => Volatile.Read(ref _checks);

        public Task<Result<Session, AuthError>> Verify(string bearer) =>
            ((IAuthVerifier)inner).Verify(bearer);

        public Task<Result<Session, AuthError>> SignIn(string email, string password)
        {
            Interlocked.Increment(ref _checks);
            return inner.SignIn(email, password);
        }

        public IReadOnlyList<DemoLogin> DemoLogins() => inner.DemoLogins();
    }

    private sealed class ThrottledFactory(int maxFailures) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            var settings = KebabWebFactory.HermeticSettings();
            settings["KEBAB_LOGIN_MAX_FAILURES"] = maxFailures.ToString(CultureInfo.InvariantCulture);
            KebabWebFactory.Harden(builder, settings);
            builder.ConfigureServices(services =>
            {
                var existing = services.Single(service => service.ServiceType == typeof(IAuthVerifier));
                services.Remove(existing);
                services.AddSingleton(provider => new CountingLogin(
                    (ICredentialLogin)provider.GetRequiredService<Kebab.Infrastructure.MemoryAuth.MemoryAuthVerifier>()));
                services.AddSingleton<IAuthVerifier>(provider => provider.GetRequiredService<CountingLogin>());
            });
        }
    }

    /// <summary>Two of these share one counter, the way two replicas share a store.</summary>
    private sealed class SharedThrottleFactory(LoginThrottlePolicy policy, ILoginThrottle shared)
        : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            KebabWebFactory.Harden(builder, KebabWebFactory.HermeticSettings());
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<ILoginThrottle>();
                services.RemoveAll<LoginThrottlePolicy>();
                services.AddSingleton(policy);
                services.AddSingleton(shared);
            });
        }
    }
}
