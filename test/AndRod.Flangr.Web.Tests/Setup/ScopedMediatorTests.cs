using System.Security.Claims;
using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.Web.Setup;
using Mediator;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace AndRod.Flangr.Web.Tests.Setup;

public class ScopedMediatorTests
{
    private sealed record WhoAmI : IQuery<CurrentUser?>;

    /// <summary>Answers with the user the scope it was resolved in is signed in as.</summary>
    private sealed class WhoAmISender(ICurrentUser user) : ISender
    {
        public ValueTask<TResponse> Send<TResponse>(IQuery<TResponse> query, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult((TResponse)(object?)user.User!);

        public ValueTask<TResponse> Send<TResponse>(ICommand<TResponse> command, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public ValueTask<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public ValueTask<object?> Send(object message, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamQuery<TResponse> query, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamCommand<TResponse> command, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public IAsyncEnumerable<object?> CreateStream(object message, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private static ScopedMediator Create(ClaimsPrincipal principal, out ServiceProvider provider)
    {
        AuthenticationStateProvider auth = Substitute.For<AuthenticationStateProvider>();
        auth.GetAuthenticationStateAsync().Returns(new AuthenticationState(principal));

        ServiceCollection services = new();
        services.AddScoped<CurrentUserAccessor>();
        services.AddScoped<ICurrentUser>(sp => sp.GetRequiredService<CurrentUserAccessor>());
        services.AddScoped<ISender>(sp => new WhoAmISender(sp.GetRequiredService<ICurrentUser>()));
        services.AddSingleton(auth);
        services.AddScoped<ScopedMediator>();
        provider = services.BuildServiceProvider(validateScopes: true);
        return provider.CreateScope().ServiceProvider.GetRequiredService<ScopedMediator>();
    }

    [Fact]
    public async Task QueryAsync_CarriesTheSignedInUserIntoTheScope()
    {
        AuthenticatedUser viewer = new("u1", "vera", "Vera", SignInMethod.Local, Role.Viewer, "stamp");
        ClaimsPrincipal principal = SessionClaims.ToPrincipal(viewer, "sid", DateTimeOffset.UnixEpoch, "Cookies");
        ScopedMediator mediator = Create(principal, out ServiceProvider provider);
        await using ServiceProvider _ = provider;

        CurrentUser? result = await mediator.QueryAsync(new WhoAmI(), TestContext.Current.CancellationToken);

        Assert.Equal(new CurrentUser("u1", "vera", "Vera", SignInMethod.Local, Role.Viewer), result);
    }

    [Fact]
    public async Task QueryAsync_Anonymous_HasNoUserInTheScope()
    {
        ScopedMediator mediator = Create(new ClaimsPrincipal(new ClaimsIdentity()), out ServiceProvider provider);
        await using ServiceProvider _ = provider;

        CurrentUser? result = await mediator.QueryAsync(new WhoAmI(), TestContext.Current.CancellationToken);

        Assert.Null(result);
    }
}
