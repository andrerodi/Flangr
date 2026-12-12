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
/// The setup code of a fresh install. Its hash is stored in the database (<see cref="PendingSetupCode"/>), so the
/// same code works across restarts; the code itself is only written to the log, once, when it is created. A
/// singleton: it reads through a scope of its own.
/// </summary>
public sealed partial class SetupCodeStore(IServiceScopeFactory scopes, ILogger<SetupCodeStore> logger, TimeProvider time)
    : ISetupCode
{
    /// <summary>Uppercase letters and digits without the look-alikes 0, O, 1, I and L.</summary>
    public const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    public const int CodeLength = 10;

    /// <summary>The text before the code in its log line; <c>install.sh</c> looks for it.</summary>
    public const string LogMarker = "Setup code:";

    private volatile byte[]? _hash;

    public bool IsActive => _hash is not null;

    public bool Matches(string code)
    {
        byte[]? expected = _hash;
        return expected is not null && CryptographicOperations.FixedTimeEquals(expected, Hash(code));
    }

    public void Consume() => _hash = null;

    /// <summary>
    /// Activates the stored code when no enabled administrator exists, creating and logging one if none is stored
    /// yet; otherwise removes a stale one.
    /// </summary>
    /// <returns>The code if this call created it, otherwise <c>null</c>.</returns>
    public async Task<string?> EnsureAsync(CancellationToken cancellationToken = default)
    {
        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        IAppDbContext db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();

        if (await db.Users.AnyAsync(u => u.Role == Role.Admin && u.IsEnabled, cancellationToken))
        {
            _hash = null;
            await db.SetupCodes.ExecuteDeleteAsync(cancellationToken);
            return null;
        }

        PendingSetupCode? stored = await db.SetupCodes.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        if (stored is not null)
        {
            _hash = stored.Hash;
            LogSetupCodeWaiting(stored.CreatedAt);
            return null;
        }

        return await CreateAsync(db, cancellationToken);
    }

    /// <summary>Replaces the stored code with a new one, e.g. for tests that need to know it.</summary>
    public async Task<string> RenewAsync(CancellationToken cancellationToken = default)
    {
        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        IAppDbContext db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
        await db.SetupCodes.ExecuteDeleteAsync(cancellationToken);
        return await CreateAsync(db, cancellationToken);
    }

    private async Task<string> CreateAsync(IAppDbContext db, CancellationToken cancellationToken)
    {
        string code = RandomNumberGenerator.GetString(Alphabet, CodeLength);
        byte[] hash = Hash(code);
        db.SetupCodes.Add(new PendingSetupCode { Hash = hash, CreatedAt = time.GetUtcNow() });
        await db.SaveChangesAsync(cancellationToken);

        _hash = hash;
        string formatted = $"{code[..5]}-{code[5..]}";
        LogSetupCode(formatted);
        return formatted;
    }

    private static byte[] Hash(string code) =>
        SHA256.HashData(Encoding.UTF8.GetBytes(code.Replace("-", "").Replace("﻿", "").Trim().ToUpperInvariant()));

    [LoggerMessage(Level = LogLevel.Warning, Message = "First start: no administrator exists. " + LogMarker + " {SetupCode}")]
    private partial void LogSetupCode(string setupCode);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "First start: no administrator exists. The setup code was logged when it was created, at {CreatedAt:u}"
    )]
    private partial void LogSetupCodeWaiting(DateTimeOffset createdAt);
}
