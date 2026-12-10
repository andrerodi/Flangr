using AndRod.Flangr.Application.Persistence;
using AndRod.Flangr.Domain.Licensing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AndRod.Flangr.Application.Licensing;

/// <summary>
/// At start, before the app serves requests, creates the <see cref="Installation"/> if there is none (through
/// <see cref="InstallationQueries.EnsureThisInstallationAsync"/>, as the stored license cache does when it loads first).
/// It runs outside any request, so it never waits for a command's write lock.
/// </summary>
internal sealed class InstallationHousekeeping(IServiceScopeFactory scopes) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        // Awaited, so the installation exists before the web server starts: the license state only reads it.
        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        IAppDbContext db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();

        await db.EnsureThisInstallationAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
