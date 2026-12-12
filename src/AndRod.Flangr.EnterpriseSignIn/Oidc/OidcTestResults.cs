using System.Collections.Concurrent;
using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.Security;

namespace AndRod.Flangr.EnterpriseSignIn.Oidc;

/// <summary>
/// What an OpenID Connect test run saw: the claims of the provider and the role they would give, or why the round
/// trip failed before there were any claims.
/// </summary>
/// <param name="Error">The failure message of the handler (never a stack trace), or null when the provider answered.</param>
public sealed record OidcTestResult(IReadOnlyList<(string Type, string Value)> Claims, Role? Role, string? Error = null);

/// <summary>The results of OpenID Connect test runs, in memory for five minutes; enough to show them once.</summary>
public sealed class OidcTestResults(TimeProvider time)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    // Test runs are rare and need an admin; the cap only keeps a misbehaving loop from growing the memory.
    private const int CAPACITY = 100;

    private readonly ConcurrentDictionary<string, (OidcTestResult Result, DateTimeOffset Expires)> _results = new();

    /// <summary>Keeps a result and returns its new, unguessable id.</summary>
    public string Add(OidcTestResult result)
    {
        DateTimeOffset now = time.GetUtcNow();
        foreach ((string key, (OidcTestResult, DateTimeOffset Expires) entry) in _results)
        {
            if (entry.Expires <= now)
            {
                _results.TryRemove(new KeyValuePair<string, (OidcTestResult, DateTimeOffset)>(key, entry));
            }
        }

        // All results live equally long, so the earliest expiry is the oldest result.
        while (_results.Count >= CAPACITY && !_results.IsEmpty)
        {
            KeyValuePair<string, (OidcTestResult, DateTimeOffset Expires)> oldest = _results.MinBy(e => e.Value.Expires);
            _results.TryRemove(oldest);
        }

        string id = SessionClaims.NewSessionId();
        _results[id] = (result, now + Lifetime);
        return id;
    }

    /// <summary>The result, or null when the id is unknown or the result has expired.</summary>
    public OidcTestResult? Get(string id) =>
        _results.TryGetValue(id, out (OidcTestResult Result, DateTimeOffset Expires) entry) && entry.Expires > time.GetUtcNow()
            ? entry.Result
            : null;
}
