using AndRod.Flangr.Application.Licensing;
using AndRod.Flangr.Application.Licensing.GetLicenseOverview;
using AndRod.Flangr.Application.Licensing.UploadLicense;
using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Base.Domain.ValueObjects;
using AndRod.Flangr.Domain.DataSources.OpcUa;
using AndRod.Flangr.Domain.Licensing;
using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.Infrastructure.Persistence;
using AndRod.Flangr.Infrastructure.Tests.Setup;
using Ardalis.Result;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace AndRod.Flangr.Infrastructure.Tests.Licensing;

public sealed class LicenseCommandsTests : IAsyncDisposable
{
    private static readonly string[] Licensed = [LicenseFeatures.EnterpriseSignIn];
    private static readonly DateOnly NextYear = DateOnly.FromDateTime(DateTime.UtcNow).AddYears(1);

    private readonly MediatorTestHost _host = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private async Task<string?> StoredLicenseTextAsync()
    {
        await using AppDbContext db = _host.Db.CreateContext();
        return (await db.Installations.SingleAsync(Ct)).LicenseText;
    }

    private static OpcUaDataSource NewSource(string name) =>
        OpcUaDataSource.Create(
            name,
            OpcUaDataSourceConfiguration.Create(
                new Uri("opc.tcp://plc-01.local:4840"),
                "Basic256Sha256",
                "operator",
                Secret.Create("s3cret").Value
            )
        );

    [Fact]
    public async Task Upload_Valid_StoresAndReturnsIt()
    {
        string license = await _host.SignLicenseAsync(NextYear, Licensed);

        Result<LicenseInfo> result = await _host.SendAsync(new UploadLicenseCommand(license));

        Assert.True(result.IsSuccess);
        Assert.Equal(LicenseStatus.Valid, result.Value.Status);
        Assert.True(result.Value.Features.SetEquals(Licensed));
        Assert.Equal(NextYear, result.Value.UpdatesUntil);
        Assert.Equal(await _host.InstallationIdAsync(), result.Value.InstallationId);
        Assert.Equal(license, await StoredLicenseTextAsync());
        _host.License.Received(1).Invalidate();
    }

    [Fact]
    public async Task Upload_Valid_InvalidatesTheLicenseStateAfterCommit()
    {
        string license = await _host.SignLicenseAsync(NextYear, Licensed);
        bool? committed = null;
        _host.License.When(l => l.Invalidate()).Do(_ => committed = IsCommitted());

        Result<LicenseInfo> result = await _host.SendAsync(new UploadLicenseCommand(license));

        Assert.True(result.IsSuccess);
        Assert.True(committed);
    }

    /// <summary>Whether no transaction is open on the shared test connection (SQLite allows no nested ones).</summary>
    private bool IsCommitted()
    {
        using AppDbContext db = _host.Db.CreateContext();
        try
        {
            using var transaction = db.Database.BeginTransaction();
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    [Fact]
    public async Task Upload_Invalid_KeepsTheStoredLicense()
    {
        string license = await _host.SignLicenseAsync(NextYear, Licensed);
        Assert.True((await _host.SendAsync(new UploadLicenseCommand(license))).IsSuccess);
        string tampered = license.Replace(LicenseFeatures.EnterpriseSignIn, "EnterpriseSignOn", StringComparison.Ordinal);
        Assert.NotEqual(license, tampered);

        Result<LicenseInfo> result = await _host.SendAsync(new UploadLicenseCommand(tampered));

        Assert.Equal(ResultStatus.Invalid, result.Status);
        Assert.Equal("License", Assert.Single(result.ValidationErrors).Identifier);
        Assert.Equal(license, await StoredLicenseTextAsync());
        LicenseInfo state = await _host.CreateLicenseService().GetAsync(Ct);
        Assert.Equal(LicenseStatus.Valid, state.Status);
    }

    [Fact]
    public async Task Upload_WrongInstallation_IsRejected()
    {
        await _host.InstallationIdAsync();
        string otherInstallation = MediatorTestHost.SignLicense(InstallationId.New(), NextYear, Licensed);

        Result<LicenseInfo> wrong = await _host.SendAsync(new UploadLicenseCommand(otherInstallation));

        Assert.Equal(ResultStatus.Invalid, wrong.Status);
        Assert.Contains("another installation", Assert.Single(wrong.ValidationErrors).ErrorMessage);
        Assert.Null(await StoredLicenseTextAsync());
        _host.License.DidNotReceive().Invalidate();
    }

    [Fact]
    public async Task Upload_AsEngineer_IsForbidden()
    {
        string license = await _host.SignLicenseAsync(NextYear, Licensed);
        CurrentUser engineer = new("e", "engineer", "Engineer", SignInMethod.Local, Role.Engineer);

        Result<LicenseInfo> result = await _host.AsUser(engineer).SendAsync(new UploadLicenseCommand(license));

        Assert.Equal(ResultStatus.Forbidden, result.Status);
        Assert.Null(await StoredLicenseTextAsync());
    }

    [Fact]
    public async Task Upload_UpdatesDatePassed_IsStillValid()
    {
        DateOnly lastYear = DateOnly.FromDateTime(DateTime.UtcNow).AddYears(-1);
        string license = await _host.SignLicenseAsync(lastYear, Licensed);

        Result<LicenseInfo> result = await _host.SendAsync(new UploadLicenseCommand(license));

        Assert.True(result.IsSuccess);
        Assert.Equal(LicenseStatus.Valid, result.Value.Status);
        Assert.Equal(license, await StoredLicenseTextAsync());
    }

    [Fact]
    public async Task Overview_WithoutLicense_UpdatesHaveNotEnded()
    {
        _host.UseLicense(LicenseInfo.None(InstallationId.New()));
        CurrentUser viewer = new("v", "viewer", "Viewer", SignInMethod.Local, Role.Viewer);

        Result<LicenseOverview> result = await _host.AsUser(viewer).QueryAsync(new GetLicenseOverviewQuery());

        Assert.True(result.IsSuccess);
        Assert.False(result.Value.UpdatesEnded);
    }

    [Theory]
    [InlineData(-1, true)]
    [InlineData(0, false)]
    [InlineData(30, false)]
    public async Task Overview_ValidLicense_UpdatesEndedAfterTheLastDay(int daysFromToday, bool ended)
    {
        DateOnly today = DateOnly.FromDateTime(DateTime.UtcNow);
        _host.UseLicense(Valid(today.AddDays(daysFromToday)));

        Result<LicenseOverview> result = await _host.QueryAsync(new GetLicenseOverviewQuery());

        Assert.Equal(ended, result.Value.UpdatesEnded);
    }

    [Fact]
    public async Task Overview_WrongInstallation_UpdatesHaveNotEnded()
    {
        _host.UseLicense(Valid(new DateOnly(2020, 1, 1)) with { Status = LicenseStatus.WrongInstallation });

        Result<LicenseOverview> result = await _host.QueryAsync(new GetLicenseOverviewQuery());

        Assert.False(result.Value.UpdatesEnded);
    }

    private static LicenseInfo Valid(DateOnly updatesUntil) =>
        new(LicenseStatus.Valid, "Acme", updatesUntil, Licensed.ToHashSet(), InstallationId.New(), null);

    [Fact]
    public void LicenseInfo_With_Features_StillIgnoresCase()
    {
        LicenseInfo info = LicenseInfo.None(InstallationId.New()) with
        {
            Features = new HashSet<string> { "enterprisesignin" },
        };

        Assert.Contains(LicenseFeatures.EnterpriseSignIn, info.Features);
    }

    [Fact]
    public async Task Upload_BeforeTheInstallationExists_IsAnErrorAndCreatesNone()
    {
        string license = MediatorTestHost.SignLicense(InstallationId.New(), NextYear, Licensed);

        Result<LicenseInfo> result = await _host.SendAsync(new UploadLicenseCommand(license));

        Assert.Equal(ResultStatus.Error, result.Status);
        await using AppDbContext db = _host.Db.CreateContext();
        Assert.Equal(0, await db.Installations.CountAsync(Ct));
    }

    [Fact]
    public async Task Upload_ChangedConcurrently_IsAConflict()
    {
        MediatorTestHost? host = null;
        await using MediatorTestHost created = new(services =>
            services.AddScoped(_ =>
                host!.Db.CreateContext(
                    new BeforeSaveInterceptor(context =>
                    {
                        // A license is stored between the handler's read and its save. The in-memory database has
                        // one connection, so it writes inside the command's transaction.
                        using AppDbContext other = host!.Db.CreateContext();
                        other.Database.UseTransaction(context.Database.CurrentTransaction?.GetDbTransaction());
                        other.Installations.Single().StoreLicense("<License/>");
                        other.SaveChanges();
                    })
                )
            )
        );
        host = created;
        string license = await host.SignLicenseAsync(NextYear, Licensed);

        Result<LicenseInfo> result = await host.SendAsync(new UploadLicenseCommand(license));

        Assert.Equal(ResultStatus.Conflict, result.Status);
    }

    /// <summary>Runs <paramref name="action"/> once, with the saving context, before the first save.</summary>
    private sealed class BeforeSaveInterceptor(Action<DbContext> action) : SaveChangesInterceptor
    {
        private Action<DbContext>? _action = action;

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            Interlocked.Exchange(ref _action, null)?.Invoke(eventData.Context!);
            return ValueTask.FromResult(result);
        }
    }
}
