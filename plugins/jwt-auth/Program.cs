using Kebab.Infrastructure.Bus;
using Kebab.Infrastructure.JwtAuth;

await NatsSidecar.RunAsync(bus =>
    new AuthStoreConsumer(bus, JwtSidecar.Create(Environment.GetEnvironmentVariable)));
