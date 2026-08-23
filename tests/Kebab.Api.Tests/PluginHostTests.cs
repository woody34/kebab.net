using System.Net.Http.Json;
using Kebab.Infrastructure.Bus;
using Kebab.Infrastructure.Sql;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Kebab.Api.Tests;

public sealed class PluginHostTests
{
    [Fact]
    public void Loads_the_memory_data_plugin_by_id()
    {
        var plugin = PluginLoader.LoadData("memory");
        Assert.Equal("memory", plugin.Id);
        var binding = plugin.Create(new PluginContext(_ => null));
        Assert.NotNull(binding.Stores.Articles);
        Assert.Null(binding.Startup);
    }

    [Fact]
    public void Loads_memory_and_filesystem_object_plugins_by_id()
    {
        Assert.Equal("memory", PluginLoader.LoadObject("memory").Id);
        var filesystem = PluginLoader.LoadObject("filesystem");
        Assert.Equal("filesystem", filesystem.Id);
        var directory = Path.Combine(Path.GetTempPath(), "kebab-plugin-fs-" + Guid.NewGuid().ToString("n"));
        Directory.CreateDirectory(directory);
        try
        {
            var store = filesystem.Create(new PluginContext(key => key == "KEBAB_ASSET_DIR" ? directory : null));
            Assert.NotNull(store);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Loads_sql_mongo_and_azure_plugins_by_id()
    {
        Assert.Equal("sqlserver", PluginLoader.LoadData("sqlserver").Id);
        Assert.Equal("mongodb", PluginLoader.LoadData("mongodb").Id);
        Assert.Equal("azure", PluginLoader.LoadObject("azure").Id);
    }

    [Fact]
    public void Loads_a_data_plugin_from_an_assembly_path()
    {
        var path = typeof(SqlStores).Assembly.Location;
        var plugin = PluginLoader.LoadData(path);
        Assert.Equal("sqlserver", plugin.Id);
    }

    [Fact]
    public void Loads_memory_jwt_better_auth_and_entra_plugins_by_id()
    {
        Assert.Equal("memory", PluginLoader.LoadAuth("memory").Id);
        Assert.Equal("jwt", PluginLoader.LoadAuth("jwt").Id);
        Assert.Equal("better-auth", PluginLoader.LoadAuth("better-auth").Id);
        Assert.Equal("entra", PluginLoader.LoadAuth("entra").Id);
    }

    [Fact]
    public async Task Reports_entra_when_that_auth_plugin_is_selected()
    {
        using var factory = new EntraAuthPluginFactory();
        var body = await factory.CreateClient().GetFromJsonAsync<PluginIdBody>("/api/auth/plugin");
        Assert.Equal("entra", body!.Id);
    }

    [Fact]
    public void Unknown_data_plugin_is_rejected()
    {
        var error = Assert.Throws<InvalidOperationException>(() => PluginLoader.LoadData("not-a-plugin"));
        Assert.Contains("IDataPlugin", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Api_assembly_does_not_compile_against_vendor_persistence_plugins()
    {
        var names = typeof(Program).Assembly.GetReferencedAssemblies().Select(assembly => assembly.Name).ToHashSet();
        Assert.DoesNotContain("Kebab.Plugin.Memory", names);
        Assert.DoesNotContain("Kebab.Plugin.Mongo", names);
        Assert.DoesNotContain("Kebab.Plugin.Sql", names);
        Assert.DoesNotContain("Kebab.Plugin.AzureBlobs", names);
        Assert.DoesNotContain("Kebab.Plugin.FileSystem", names);
        Assert.DoesNotContain("Kebab.Infrastructure.Sql", names);
        Assert.DoesNotContain("Kebab.Infrastructure.Mongo", names);
        Assert.DoesNotContain("Kebab.Infrastructure.AzureBlobs", names);
        Assert.DoesNotContain("Kebab.Plugin.MemoryAuth", names);
        Assert.DoesNotContain("Kebab.Plugin.JwtAuth", names);
        Assert.DoesNotContain("Kebab.Plugin.BetterAuth", names);
        Assert.DoesNotContain("Kebab.Plugin.EntraAuth", names);
        Assert.DoesNotContain("Kebab.Infrastructure.MemoryAuth", names);
        Assert.DoesNotContain("Kebab.Infrastructure.JwtAuth", names);
        Assert.DoesNotContain("Kebab.Infrastructure.BetterAuth", names);
        Assert.DoesNotContain("Kebab.Infrastructure.EntraAuth", names);
    }

    [Fact]
    public void Host_refuses_to_start_when_the_data_plugin_is_unknown()
    {
        using var factory = new UnknownDataPluginFactory();
        var error = Assert.ThrowsAny<Exception>(() => factory.CreateClient());
        Assert.Contains("not-a-plugin", error.ToString(), StringComparison.Ordinal);
    }

    private sealed record PluginIdBody(string Id);
}

public sealed class UnknownDataPluginFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        var settings = KebabWebFactory.HermeticSettings();
        settings["KEBAB_DATA_PLUGIN"] = "not-a-plugin";
        settings["KEBAB_REPOSITORY"] = "";
        KebabWebFactory.Harden(builder, settings);
    }
}

public sealed class EntraAuthPluginFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        var settings = KebabWebFactory.HermeticSettings();
        settings["KEBAB_AUTH"] = "";
        settings["KEBAB_AUTH_PLUGIN"] = "entra";
        settings["KEBAB_ENTRA_AUTHORITY"] = "http://127.0.0.1:8443/tenant/v2.0";
        settings["KEBAB_ENTRA_CLIENT_ID"] = "test-client";
        settings["KEBAB_ENTRA_ALLOW_HTTP"] = "true";
        KebabWebFactory.Harden(builder, settings);
    }
}
