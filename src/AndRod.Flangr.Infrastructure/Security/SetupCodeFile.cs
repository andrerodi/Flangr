using System.Security.Cryptography;
using System.Text;
using AndRod.Flangr.Application.Persistence;
using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AndRod.Flangr.Infrastructure.Security;

/// <summary>
/// The setup code of a fresh install, kept in memory and in a file (mode 0600) in the data directory, so the
/// operator can read it from the log or the file. A singleton: it reads through a scope of its own.
/// </summary>
public sealed partial class SetupCodeFile(
    string dataDirectory,
    IServiceScopeFactory scopes,
    ILogger<SetupCodeFile> logger,
    TimeProvider time
) : ISetupCode
{
    public const string FileName = "setup-code.txt";

    /// <summary>Uppercase letters and digits without the look-alikes 0, O, 1, I and L.</summary>
    public const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    public const int CodeLength = 10;

    private volatile string? _code;

    public string FilePath { get; } = Path.Combine(dataDirectory, FileName);

    public bool IsActive => _code is not null;

    public bool Matches(string code)
    {
        string? current = _code;
        if (current is null)
        {
            return false;
        }

        byte[] expected = Encoding.UTF8.GetBytes(current);
        byte[] given = Encoding.UTF8.GetBytes(Normalize(code));
        return CryptographicOperations.FixedTimeEquals(expected, given);
    }

    public void Consume()
    {
        _code = null;
        DeleteFile();
    }

    /// <summary>Creates and publishes a code when no enabled administrator exists; otherwise removes a stale file.</summary>
    public async Task EnsureAsync(CancellationToken cancellationToken = default)
    {
        bool adminExists;
        await using (AsyncServiceScope scope = scopes.CreateAsyncScope())
        {
            IAppDbContext db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
            adminExists = await db.Users.AnyAsync(u => u.Role == Role.Admin && u.IsEnabled, cancellationToken);
        }

        if (adminExists)
        {
            _code = null;
            DeleteFile();
            return;
        }

        string code = Generate();
        Directory.CreateDirectory(dataDirectory);
        await WriteFileAsync(code, cancellationToken);
        _code = code;
        LogSetupCode(Format(code), FilePath);
    }

    private async Task WriteFileAsync(string code, CancellationToken cancellationToken)
    {
        // UnixCreateMode only applies to new files, so a leftover file (and its mode) is removed first.
        File.Delete(FilePath);
        FileStreamOptions options = new() { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
        {
            // Set at creation, so the code is never readable by others, not even briefly.
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        await using StreamWriter writer = new(FilePath, new UTF8Encoding(false), options);
        await writer.WriteLineAsync(Format(code).AsMemory(), cancellationToken);
        await writer.WriteLineAsync($"Created {time.GetUtcNow():u}; deleted after the first administrator is created.");
    }

    private void DeleteFile()
    {
        try
        {
            File.Delete(FilePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogDeleteFailed(ex, FilePath);
        }
    }

    private static string Generate() => RandomNumberGenerator.GetString(Alphabet, CodeLength);

    private static string Format(string code) => $"{code[..5]}-{code[5..]}";

    private static string Normalize(string code) => code.Replace("-", "").Replace("\uFEFF", "").Trim().ToUpperInvariant();

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "First start: no administrator exists. Setup code: {SetupCode} (also in {Path})"
    )]
    private partial void LogSetupCode(string setupCode, string path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The setup code file {Path} could not be deleted")]
    private partial void LogDeleteFailed(Exception exception, string path);
}
