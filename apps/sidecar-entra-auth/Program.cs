using Kebab.Infrastructure.Bus;
using Kebab.Infrastructure.EntraAuth;

await NatsSidecar.RunAsync(bus =>
    new AuthStoreConsumer(bus, EntraSidecar.Create(Environment.GetEnvironmentVariable)));
