using AndRod.Flangr.Domain.DataSources.Plugin;
using AndRod.Flangr.Domain.Licensing;
using Ardalis.Result;

namespace AndRod.Flangr.Domain.Tests.DataSources;

public class PluginDataSourceTests
{
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_rejects_empty_plugin_type(string pluginType)
    {
        Result<PluginDataSource> result = PluginDataSource.Create("Line 1", pluginType);

        Assert.Equal(ResultStatus.Invalid, result.Status);
    }

    [Fact]
    public void Create_rejects_plugin_type_over_100()
    {
        Result<PluginDataSource> result = PluginDataSource.Create("Line 1", new string('a', 101));

        Assert.Equal(ResultStatus.Invalid, result.Status);
        Assert.Equal(ResultStatus.Ok, PluginDataSource.Create("Line 1", new string('a', 100)).Status);
    }

    [Fact]
    public void Create_keeps_name_and_type()
    {
        PluginDataSource source = PluginDataSource.Create("Line 1", "test-source").Value;

        Assert.Equal("Line 1", source.Name);
        Assert.Equal("test-source", source.PluginType);
        Assert.IsType<PluginDataSourceConfiguration>(source.Configuration);
    }

    [Fact]
    public void Rename_uses_the_data_source_name_rules()
    {
        PluginDataSource source = PluginDataSource.Create("Line 1", "test-source").Value;

        Assert.Equal(ResultStatus.Invalid, source.Rename("a").Status);
        Assert.Equal("Line 1", source.Name);
        Assert.True(source.Rename("Line 2").IsSuccess);
        Assert.Equal("Line 2", source.Name);
    }

    [Fact]
    public void Touch_bumps_version()
    {
        PluginDataSource source = PluginDataSource.Create("Line 1", "test-source").Value;
        long before = source.Version;

        source.Touch();

        Assert.Equal(before + 1, source.Version);
    }

    [Fact]
    public void Variable_create_keeps_address_and_name()
    {
        var variable = PluginDataSourceVariable.Create("dbA.B", "Temp");

        Assert.Equal("dbA.B", variable.Path);
        Assert.Equal("Temp", variable.Name);
    }

    [Fact]
    public void Catalog_contains_S7Plus_with_display_name()
    {
        LicenseFeatureInfo? info = LicenseFeatures.Find(LicenseFeatures.S7Plus);

        Assert.NotNull(info);
        Assert.Equal("S7Plus", info.Name);
        Assert.Equal("Siemens S7comm-Plus", info.DisplayName);
        Assert.True(info.Available);
    }
}
