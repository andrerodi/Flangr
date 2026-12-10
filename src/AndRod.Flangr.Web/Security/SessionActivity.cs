using System.Collections.Concurrent;

namespace AndRod.Flangr.Web.Security;

/// <summary>
/// When each session was last used, and which sessions were signed out, in memory. After an app restart a session
/// starts a fresh idle clock, and the signed-out sessions are forgotten: a copy of a cookie that was signed out
/// before the restart works again until a session limit or the cookie's own lifetime ends it.
/// </summary>
public sealed class SessionActivity(TimeProvider time)
{
    private static readonly TimeSpan Retention = TimeSpan.FromDays(31);

    private readonly ConcurrentDictionary<string, DateTimeOffset> _last = new();

    // Session id to the time from which no copy of its cookie can be valid any more.
    private readonly ConcurrentDictionary<string, DateTimeOffset> _revoked = new();

    private static readonly TimeSpan PruneEvery = TimeSpan.FromHours(1);
    private long _nextPruneTicks;

    public void Touch(string sessionId)
    {
        DateTimeOffset now = time.GetUtcNow();
        _last[sessionId] = now;
        PruneIfDue(now);
    }

    /// <summary>The last use of a session; an unknown session counts as used now.</summary>
    /// <remarks>
    /// Unknown is what every session is after an app restart, so it must not end the session. A signed-out session
    /// never gets here: <see cref="IsRevoked"/> stops it first.
    /// </remarks>
    public DateTimeOffset LastActivity(string sessionId) => _last.GetOrAdd(sessionId, _ => time.GetUtcNow());

    /// <summary>
    /// Ends a session for every copy of its cookie: other tabs, other browsers, a copied cookie. Kept for the
    /// cookie's lifetime, the longest any copy issued until now can be accepted by the cookie handler.
    /// </summary>
    public void Revoke(string sessionId)
    {
        DateTimeOffset now = time.GetUtcNow();
        _revoked[sessionId] = now + AuthenticationSetup.CookieLifetime;
        _last.TryRemove(sessionId, out _);
        PruneIfDue(now);
    }

    public bool IsRevoked(string sessionId) => _revoked.ContainsKey(sessionId);

    private void PruneIfDue(DateTimeOffset now)
    {
        // At most once an hour; the compare-exchange lets exactly one thread of several do it.
        long due = Interlocked.Read(ref _nextPruneTicks);
        if (now.UtcTicks < due || Interlocked.CompareExchange(ref _nextPruneTicks, (now + PruneEvery).UtcTicks, due) != due)
        {
            return;
        }

        foreach ((string id, DateTimeOffset at) in _last)
        {
            if (now - at > Retention)
            {
                _last.TryRemove(new KeyValuePair<string, DateTimeOffset>(id, at));
            }
        }

        foreach ((string id, DateTimeOffset until) in _revoked)
        {
            if (now > until)
            {
                _revoked.TryRemove(new KeyValuePair<string, DateTimeOffset>(id, until));
            }
        }
    }
}
