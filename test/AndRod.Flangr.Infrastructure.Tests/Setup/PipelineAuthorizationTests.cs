using AndRod.Flangr.Application.DataTargets.RabbitMq.CreateRabbitMqDataTarget;
using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.DataTargets;
using AndRod.Flangr.Domain.Security;
using Ardalis.Result;

namespace AndRod.Flangr.Infrastructure.Tests.Setup;

/// <summary>Authorization through the real mediator pipeline.</summary>
public sealed class PipelineAuthorizationTests : IAsyncDisposable
{
    private readonly MediatorTestHost _host = new();

    private static readonly CreateRabbitMqDataTargetCommand Command = new("Broker", "amqp://broker", null, "values");

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    [Fact]
    public async Task EngineerCommand_WithoutUser_ReturnsUnauthorized()
    {
        Result<DataTargetId> result = await _host.AsUser(null).SendAsync(Command);

        Assert.Equal(ResultStatus.Unauthorized, result.Status);
    }

    [Fact]
    public async Task EngineerCommand_AsViewer_ReturnsForbidden()
    {
        CurrentUser viewer = new("v", "viewer", "Viewer", SignInMethod.Local, Role.Viewer);

        Result<DataTargetId> result = await _host.AsUser(viewer).SendAsync(Command);

        Assert.Equal(ResultStatus.Forbidden, result.Status);
    }
}
