using System.Security.Claims;
using AndRod.Flangr.Application.DataSources.OpcUa.GetOpcUaDataSource;
using AndRod.Flangr.Application.DependencyInjection;
using AndRod.Flangr.Application.Persistence;
using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Base.DependencyInjection;
using AndRod.Flangr.Domain.DataSources;
using AndRod.Flangr.Domain.DependencyInjection;
using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.Infrastructure.Persistence;
using AndRod.Flangr.Web.Setup;
using Ardalis.Result;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace AndRod.Flangr.Web.Tests.Setup;

/// <summary>The scoped mediator over the real pipeline and a real SQLite database.</summary>
public sealed class ScopedMediatorPipelineTests : IAsyncDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly ServiceProvider _provider;

    public ScopedMediatorPipelineTests()
    {
        _connection.Open();
        ServiceCollection services = new();
        services.AddLogging().AddBase().AddDomainServices().AddApplicationServices();
        services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
        services.AddDbContext<AppDbContext>(o => o.UseSqlite(_connection));
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        _provider = services.BuildServiceProvider(validateScopes: true);

        using IServiceScope scope = _provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.Migrate();
    }

    private ScopedMediator Create(ClaimsPrincipal principal)
    {
        AuthenticationStateProvider auth = Substitute.For<AuthenticationStateProvider>();
        auth.GetAuthenticationStateAsync().Returns(new AuthenticationState(principal));
        return new ScopedMediator(_provider.GetRequiredService<IServiceScopeFactory>(), auth);
    }

    [Fact]
    public async Task QueryAsync_SignedInViewer_PassesAuthorization()
    {
        AuthenticatedUser viewer = new("u1", "vera", "Vera", SignInMethod.Local, Role.Viewer, null);

        Result<OpcUaDataSourceDetails> result = await Create(
                SessionClaims.ToPrincipal(viewer, "sid", DateTimeOffset.UnixEpoch, "Cookies")
            )
            .QueryAsync(new GetOpcUaDataSourceQuery(DataSourceId.New()), TestContext.Current.CancellationToken);

        // The data source does not exist; what matters is that the Viewer was let through.
        Assert.Equal(ResultStatus.NotFound, result.Status);
    }

    [Fact]
    public async Task QueryAsync_Anonymous_IsUnauthorized()
    {
        Result<OpcUaDataSourceDetails> result = await Create(new ClaimsPrincipal(new ClaimsIdentity()))
            .QueryAsync(new GetOpcUaDataSourceQuery(DataSourceId.New()), TestContext.Current.CancellationToken);

        Assert.Equal(ResultStatus.Unauthorized, result.Status);
    }

    public async ValueTask DisposeAsync()
    {
        await _provider.DisposeAsync();
        await _connection.DisposeAsync();
    }
}
