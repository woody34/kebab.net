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
        using var consumer = new AuthStorePlugin(bus, accounts);
        var plugin = new SidecarAuthPlugin(bus, accounts.DemoLogins());

        var signedIn = await plugin.SignIn("rhea@kebab.local", "reader");
        Assert.True(signedIn.IsOk, signedIn.Error?.Message);
        Assert.Equal("u1", signedIn.Value!.Uid);
        Assert.Equal([Role.Reader], signedIn.Value.Roles);

        var verified = await plugin.Verify("dev-admin");
        Assert.True(verified.IsOk, verified.Error?.Message);
        Assert.Equal("u3", verified.Value!.Uid);

        var refused = await plugin.SignIn("rhea@kebab.local", "nope");
        Assert.False(refused.IsOk);
        Assert.IsType<AuthError.InvalidToken>(refused.Error);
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
