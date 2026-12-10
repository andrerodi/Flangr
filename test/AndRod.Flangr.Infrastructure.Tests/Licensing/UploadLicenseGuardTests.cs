using AndRod.Flangr.Application.DataSources.Plugin;
using AndRod.Flangr.Application.Licensing;
using AndRod.Flangr.Application.Licensing.UploadLicense;
using AndRod.Flangr.Application.DataSources;
using AndRod.Flangr.Domain.DataSources;
using AndRod.Flangr.Infrastructure.Tests.Setup;
using AndRod.Flangr.Domain.DataSources.Plugin;
using Ardalis.Result;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AndRod.Flangr.Infrastructure.Tests.Licensing;

public sealed class UploadLicenseGuardTests : IAsyncDisposable
{
    private const string KIND = "test-kind";
    private const string REFUSED_BY_FAKE = "Other";
    private static readonly DateOnly NextYear = DateOnly.FromDateTime(DateTime.UtcNow).AddYears(1);

    private readonly FakeKindService _service = new();
    private readonly MediatorTestHost _host;

    public UploadLicenseGuardTests()
    {
        _host = new MediatorTestHost(services =>
        {
            services.AddSingleton(new DataSourceKind(KIND, "Test source", "icon", typeof(object), typeof(object)));
            services.AddKeyedScoped<IDataSourceKindService>(KIND, (_, _) => _service);
        });
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private async Task<string> NewLicenseAsync() => await _host.SignLicenseAsync(NextYear, [REFUSED_BY_FAKE]);

    private async Task<string?> StoredLicenseAsync()
    {
        await using var db = _host.Db.CreateContext();
        return (await db.Installations.SingleAsync(Ct)).LicenseText;
    }

    private void SeedSources(int count)
    {
        for (int i = 0; i < count; i++)
        {
            _host.Seed(PluginDataSource.Create($"Source {i}", KIND).Value);
        }
    }

    [Fact]
    public async Task Upload_dropping_feature_with_3_sources_is_refused_with_message()
    {
        string license = await NewLicenseAsync();
        SeedSources(3);

        Result<LicenseInfo> result = await _host.SendAsync(new UploadLicenseCommand(license));

        Assert.Equal(ResultStatus.Invalid, result.Status);
        Assert.Equal(
            "This license doesn't include Test source, which 3 sources use. Delete them, or get a license that includes Test source.",
            Assert.Single(result.ValidationErrors).ErrorMessage
        );
        Assert.Null(await StoredLicenseAsync());
    }

    [Fact]
    public async Task Upload_dropping_feature_with_1_source_uses_singular()
    {
        string license = await NewLicenseAsync();
        SeedSources(1);

        Result<LicenseInfo> result = await _host.SendAsync(new UploadLicenseCommand(license));

        Assert.Equal(
            "This license doesn't include Test source, which 1 source uses. Delete them, or get a license that includes Test source.",
            Assert.Single(result.ValidationErrors).ErrorMessage
        );
    }

    [Fact]
    public async Task Upload_dropping_feature_with_0_sources_is_stored()
    {
        string license = await NewLicenseAsync();

        Result<LicenseInfo> result = await _host.SendAsync(new UploadLicenseCommand(license));

        Assert.True(result.IsSuccess);
        Assert.Equal(license, await StoredLicenseAsync());
    }

    [Fact]
    public async Task Upload_when_kind_already_off_is_stored()
    {
        string license = await NewLicenseAsync();
        SeedSources(2);
        _service.State = new DataSourceKindState(false, "License required");

        Result<LicenseInfo> result = await _host.SendAsync(new UploadLicenseCommand(license));

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task Upload_keeping_the_feature_is_stored()
    {
        string license = await NewLicenseAsync();
        SeedSources(2);
        _service.Covered = true;

        Result<LicenseInfo> result = await _host.SendAsync(new UploadLicenseCommand(license));

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task Upload_when_the_kind_check_throws_is_refused_if_it_has_sources()
    {
        string license = await NewLicenseAsync();
        SeedSources(2);
        _service.Throws = true;

        Result<LicenseInfo> result = await _host.SendAsync(new UploadLicenseCommand(license));

        Assert.Equal(ResultStatus.Invalid, result.Status);
        Assert.Null(await StoredLicenseAsync());
    }

    [Fact]
    public async Task Refused_upload_deletes_nothing()
    {
        string license = await NewLicenseAsync();
        SeedSources(3);

        await _host.SendAsync(new UploadLicenseCommand(license));

        await using var db = _host.Db.CreateContext();
        Assert.Equal(3, await db.DataSources.CountAsync(Ct));
    }

    private sealed class FakeKindService : IDataSourceKindService
    {
        public DataSourceKindState State { get; set; } = DataSourceKindState.On;
        public bool Covered { get; set; }
        public bool Throws { get; set; }

        public string PluginType => KIND;
        public string DisplayName => "Test source";

        public bool IsOnWith(string licenseText, Guid installationId) =>
            Throws ? throw new InvalidOperationException("boom") : Covered;

        public object NewSettings() => throw new NotSupportedException();

        public Task<object?> LoadSettingsAsync(DataSourceId id, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<Result> SaveSettingsAsync(DataSourceId id, object settings, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<Result> CheckVariablesAsync(
            DataSourceId id,
            IReadOnlyList<DataSourceVariable> variables,
            CancellationToken ct
        ) => throw new NotSupportedException();

        public string Endpoint(object settings) => throw new NotSupportedException();

        public Result<IDataSourceConnector> CreateConnector(
            object settings,
            IReadOnlyList<DataSourceVariable> variables
        ) => throw new NotSupportedException();

        public string DefaultVariableName(DataSourceNode node) => node.Name;
    }
}
