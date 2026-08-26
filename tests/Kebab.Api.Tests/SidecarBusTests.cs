using Kebab.Domain;
using Kebab.Infrastructure.Bus;
using Kebab.Infrastructure.MemoryAuth;

namespace Kebab.Api.Tests;

public sealed class SidecarBusTests
{
    [Fact]
    public async Task Sign_in_and_bearer_verify_go_through_the_auth_bus()
    {
        var bus = new LoopbackMessageBus();
        var accounts = new MemoryAuthVerifier(MemoryAuthAccounts.TokenMap);
        using var consumer = new AuthStoreConsumer(bus, accounts);
        var client = new BusAuthClient(bus, accounts.DemoLogins());

        var signedIn = await client.SignIn("rhea@kebab.local", "reader");
        Assert.True(signedIn.IsOk, signedIn.Error?.Message);
        Assert.Equal("u1", signedIn.Value!.Uid);
        Assert.Equal([Role.Reader], signedIn.Value.Roles);

        var verified = await client.Verify("dev-admin");
        Assert.True(verified.IsOk, verified.Error?.Message);
        Assert.Equal("u3", verified.Value!.Uid);

        var refused = await client.SignIn("rhea@kebab.local", "nope");
        Assert.False(refused.IsOk);
        Assert.IsType<AuthError.InvalidToken>(refused.Error);
    }

    [Fact]
    public async Task Sign_in_without_an_auth_sidecar_is_unavailable_not_a_bad_password()
    {
        var bus = new LoopbackMessageBus();
        var client = new BusAuthClient(bus, []);
        var signedIn = await client.SignIn("ada@kebab.local", "admin");
        Assert.False(signedIn.IsOk);
        Assert.IsType<AuthError.Unavailable>(signedIn.Error);
        Assert.Contains("kebab.auth.signIn", signedIn.Error!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Object_put_without_a_consumer_is_a_backend_failure()
    {
        var store = new BusAssetStore(new BusObjectStore(new LoopbackMessageBus()), "/assets");
        var stored = await store.Put("slug/rev-1/01-list.png", [1, 2, 3]);
        Assert.False(stored.IsOk);
        Assert.IsType<PortError.Backend>(stored.Error);
    }
}
