using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.Infrastructure.Persistence;
using AndRod.Flangr.Infrastructure.Persistence.Secrets;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AndRod.Flangr.Infrastructure.Tests.Persistence;

public sealed class SignInPersistenceTests : IDisposable
{
    private const string AD_PASSWORD = "ad-s3rvice-Pa55";
    private const string OIDC_SECRET = "oidc-cl1ent-S3cret";

    private readonly SqliteDb _db = new();

    public void Dispose() => _db.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SignInSettings_RoundTrips()
    {
        SignInSettings original = SignInSettings.CreateDefault();
        Assert.True(original.UpdateSessionLimits(new SessionLimits(TimeSpan.FromHours(2), null)).IsSuccess);
        await using (AppDbContext db = _db.CreateContext())
        {
            db.SignInSettings.Add(original);
            await db.SaveChangesAsync(Ct);
        }

        await using AppDbContext read = _db.CreateContext();
        SignInSettings loaded = await read.SignInSettings.SingleAsync(Ct);

        Assert.Equal(original.Id, loaded.Id);
        Assert.Equal(TimeSpan.FromHours(2), loaded.SessionLimits.IdleTimeout);
        Assert.Null(loaded.SessionLimits.MaxSessionLength);
    }

}
