using Kebab.Infrastructure.Bus;

namespace Kebab.Infrastructure.Sql;

/// <summary>In-process SQL Server data plugin. Loaded by id <c>sqlserver</c>, never named by the host.</summary>
public sealed class SqlDataPlugin : IDataPlugin
{
    public string Id => "sqlserver";

    public DataPluginBinding Create(PluginContext context)
    {
        var connection = context.Get("KEBAB_SQLSERVER_CONNECTION")
            ?? throw new InvalidOperationException(
                "Data plugin 'sqlserver' requires KEBAB_SQLSERVER_CONNECTION.");
        return new DataPluginBinding { Stores = SqlStores.Connect(connection).ToDataStores() };
    }
}
