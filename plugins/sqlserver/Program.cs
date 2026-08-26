using Kebab.Infrastructure.Bus;
using Kebab.Infrastructure.Sql;

var connection = NatsSidecar.Require("KEBAB_SQLSERVER_CONNECTION");
SqlStores stores;
for (var attempt = 1; ; attempt++)
{
    try
    {
        stores = SqlStores.Connect(connection);
        break;
    }
    catch (Exception error) when (attempt < 30)
    {
        Console.Error.WriteLine($"SQL sidecar waiting for the database (attempt {attempt}): {error.Message}");
        await Task.Delay(TimeSpan.FromSeconds(2));
    }
}

await NatsSidecar.RunAsync(bus => new DataConsumer(bus, stores.ToDataStores()));
