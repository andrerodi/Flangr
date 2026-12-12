using AndRod.Flangr.Application.DependencyInjection;
using AndRod.Flangr.Application.Health.CheckPartnerHealth;
using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.Infrastructure.Tests.Setup;
using Ardalis.Result;

namespace AndRod.Flangr.Infrastructure.Tests.Health;

public sealed class CheckPartnerHealthCommandTests : IAsyncDisposable
{
    private readonly MediatorTestHost _host = new(services => services.AddPartnerHealthMonitor());

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    [Fact]
    public async Task Send_AsViewer_Succeeds()
    {
        CurrentUser viewer = new("v", "viewer", "Viewer", SignInMethod.Local, Role.Viewer);

        Result result = await _host.AsUser(viewer).SendAsync(new CheckPartnerHealthCommand());

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task Send_Anonymous_ReturnsUnauthorized()
    {
        Result result = await _host.AsUser(null).SendAsync(new CheckPartnerHealthCommand());

        Assert.Equal(ResultStatus.Unauthorized, result.Status);
    }
}
