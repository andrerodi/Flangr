using AndRod.Flangr.Application.Users;
using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.Infrastructure.DependencyInjection;
using AndRod.Flangr.Infrastructure.Security;
using AndRod.Flangr.Infrastructure.Tests.Setup;
using Microsoft.Extensions.DependencyInjection;

namespace AndRod.Flangr.Infrastructure.Tests.Security;

public sealed class SetupCodeFileTests : IAsyncDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "setup-code-" + Guid.NewGuid());
    private readonly MediatorTestHost _host;

    public SetupCodeFileTests()
    {
        _host = new MediatorTestHost(services => services.AddSetupCode(_directory));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private SetupCodeFile Create() =>
        _host.CreateServiceScope().ServiceProvider.GetRequiredService<SetupCodeFile>();

    [Fact]
    public async Task EnsureAsync_NoAdmin_WritesA10CharacterCodeWithMode0600()
    {
        SetupCodeFile setupCode = Create();

        await setupCode.EnsureAsync(Ct);

        Assert.True(setupCode.IsActive);
        string code = (await File.ReadAllLinesAsync(setupCode.FilePath, Ct))[0].Replace("-", "");
        Assert.Equal(10, code.Length);
        Assert.All(code, c => Assert.Contains(c, SetupCodeFile.Alphabet));
        Assert.True(setupCode.Matches(code));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(setupCode.FilePath));
        }
    }

    [Fact]
    public async Task EnsureAsync_WritesTheFileWithoutAByteOrderMark_AndMatchesIgnoresOne()
    {
        SetupCodeFile setupCode = Create();

        await setupCode.EnsureAsync(Ct);

        byte[] bytes = await File.ReadAllBytesAsync(setupCode.FilePath, Ct);
        Assert.False(bytes is [0xEF, 0xBB, 0xBF, ..]);
        string code = (await File.ReadAllLinesAsync(setupCode.FilePath, Ct))[0];
        Assert.True(setupCode.Matches("\uFEFF" + code));
    }

    [Fact]
    public async Task EnsureAsync_ExistingWorldReadableFile_IsReplacedWithMode0600()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        SetupCodeFile setupCode = Create();
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(setupCode.FilePath, "old", Ct);
        File.SetUnixFileMode(
            setupCode.FilePath,
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead
        );

        await setupCode.EnsureAsync(Ct);

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(setupCode.FilePath));
        Assert.DoesNotContain("old", await File.ReadAllTextAsync(setupCode.FilePath, Ct));
    }

    [Fact]
    public async Task EnsureAsync_EnabledAdminExists_IsInactiveAndDeletesTheFile()
    {
        SetupCodeFile setupCode = Create();
        await setupCode.EnsureAsync(Ct);
        Assert.True(File.Exists(setupCode.FilePath));
        _host.Seed(new LocalUser { UserName = "admin", Role = Role.Admin, IsEnabled = true });

        await setupCode.EnsureAsync(Ct);

        Assert.False(setupCode.IsActive);
        Assert.False(File.Exists(setupCode.FilePath));
    }

    [Fact]
    public async Task EnsureAsync_OnlyADisabledAdmin_GeneratesACode()
    {
        _host.Seed(new LocalUser { UserName = "admin", Role = Role.Admin, IsEnabled = false });
        SetupCodeFile setupCode = Create();

        await setupCode.EnsureAsync(Ct);

        Assert.True(setupCode.IsActive);
        Assert.True(File.Exists(setupCode.FilePath));
    }

    [Fact]
    public async Task Matches_IgnoresCaseAndDash()
    {
        SetupCodeFile setupCode = Create();
        await setupCode.EnsureAsync(Ct);
        string code = (await File.ReadAllLinesAsync(setupCode.FilePath, Ct))[0];

        Assert.True(setupCode.Matches(code));
        Assert.True(setupCode.Matches(code.Replace("-", "").ToLowerInvariant()));
        Assert.False(setupCode.Matches("AAAAA-AAAAA"));
        Assert.False(setupCode.Matches(""));

        setupCode.Consume();
        Assert.False(setupCode.Matches(code));
        Assert.False(File.Exists(setupCode.FilePath));
    }
}
