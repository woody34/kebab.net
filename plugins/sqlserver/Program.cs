using Kebab.Infrastructure.Bus;
using Kebab.Infrastructure.Sql;

await NatsSidecar.RunAsync(bus =>
    new DataConsumer(
        bus,
        SqlStores.Connect(NatsSidecar.Require("KEBAB_SQLSERVER_CONNECTION")).ToDataStores()));
