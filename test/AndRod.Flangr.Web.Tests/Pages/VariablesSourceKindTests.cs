using AndRod.Flangr.Application.DataSources.Plugin.GetPluginDataSource;
using AndRod.Flangr.Web.Components.Setup;
using Ardalis.Result;

namespace AndRod.Flangr.Web.Tests.Pages;

public sealed class VariablesSourceKindTests
{
    [Fact]
    public void Not_found_means_opc_ua() =>
        Assert.Equal(VariablesSourceKind.OpcUa, VariablesSourceKinds.Of(Result<PluginDataSourceDetails>.NotFound()));

    [Fact]
    public void Kind_off_or_forbidden_is_failed_not_opc_ua()
    {
        Assert.Equal(
            VariablesSourceKind.Failed,
            VariablesSourceKinds.Of(Result<PluginDataSourceDetails>.Invalid(new ValidationError("Turned off by its plugin")))
        );
        Assert.Equal(
            VariablesSourceKind.Failed,
            VariablesSourceKinds.Of(Result<PluginDataSourceDetails>.Forbidden())
        );
    }

    [Fact]
    public void Opc_ua_keeps_its_node_id_texts() =>
        Assert.Equal(
            new VariablePathTexts("Add by node id", "ns=2;s=Machine1.Temperature", "node id"),
            VariablePathTexts.OpcUa
        );
}
