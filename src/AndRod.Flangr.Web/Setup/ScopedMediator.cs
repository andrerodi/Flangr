using AndRod.Flangr.Application.Security;
using Mediator;
using Microsoft.AspNetCore.Components.Authorization;

namespace AndRod.Flangr.Web.Setup;

/// <summary>
/// Sends each command and query in a DI scope of its own, so each gets a fresh <c>IAppDbContext</c>, signed in as
/// the user of the circuit.
/// </summary>
/// <remarks>
/// In Blazor Server a scope lives as long as the circuit, i.e. for as long as the tab is open. Sharing one
/// DbContext for that long would keep tracked entities across edits, return stale data and fail on concurrent
/// clicks, as a DbContext is not thread-safe. The new scope does not know the circuit's user, so the mediator
/// reads it from the circuit's <see cref="AuthenticationStateProvider"/> and hands it over.
/// </remarks>
public sealed class ScopedMediator(IServiceScopeFactory scopes, AuthenticationStateProvider authentication)
{
    public async Task<TResponse> SendAsync<TResponse>(
        ICommand<TResponse> command,
        CancellationToken cancellationToken = default
    )
    {
        await using AsyncServiceScope scope = await CreateScopeAsync();
        return await scope.ServiceProvider.GetRequiredService<ISender>().Send(command, cancellationToken);
    }

    public async Task<TResponse> QueryAsync<TResponse>(
        IQuery<TResponse> query,
        CancellationToken cancellationToken = default
    )
    {
        await using AsyncServiceScope scope = await CreateScopeAsync();
        return await scope.ServiceProvider.GetRequiredService<ISender>().Send(query, cancellationToken);
    }

    private async Task<AsyncServiceScope> CreateScopeAsync()
    {
        AuthenticationState state = await authentication.GetAuthenticationStateAsync();

        AsyncServiceScope scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<CurrentUserAccessor>().User = SessionClaims.ToCurrentUser(state.User);
        return scope;
    }
}
