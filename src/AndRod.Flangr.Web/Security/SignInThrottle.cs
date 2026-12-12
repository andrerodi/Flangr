using System.Security.Cryptography;
using System.Text;

namespace AndRod.Flangr.Web.Security;

/// <summary>
/// Limits sign-in attempts per client address and per address plus user name, in fixed windows. Attempts are
/// counted before the password is checked, so a correct password does not get around the limit.
/// </summary>
public sealed class SignInThrottle(TimeProvider time)
{
    public const int PER_IP = 30;
    public const int PER_IP_AND_NAME = 10;
    public const int SETUP_CODE_PER_IP = 5;

    private static readonly TimeSpan _window = TimeSpan.FromMinutes(5);

    private readonly Lock _gate = new();
    private readonly Dictionary<string, Counter> _counters = [];
    private DateTimeOffset _lastSweep;

    private struct Counter
    {
        public DateTimeOffset WindowStart;
        public int Count;
    }

    /// <summary>How many counters are kept; for tests.</summary>
    internal int EntryCount
    {
        get
        {
            lock (_gate)
            {
                return _counters.Count;
            }
        }
    }

    /// <summary>Counts one sign-in attempt; false when it is over a limit and must be refused.</summary>
    public bool TryAcquire(string clientIp, string? userName)
    {
        string name = (userName ?? string.Empty).Trim().ToLowerInvariant();
        lock (_gate)
        {
            DateTimeOffset now = time.GetUtcNow();
            Sweep(now);
            // The address first: once it is refused, no entry is made for the name, so one address cannot grow
            // the table by sending a new name each time.
            if (Count("ip|" + clientIp, now) > PER_IP)
            {
                return false;
            }

            // Hashed, so a very long name cannot make a very long key.
            string nameKey = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name)));
            return Count("ip+name|" + clientIp + "|" + nameKey, now) <= PER_IP_AND_NAME;
        }
    }

    /// <summary>Counts one try of the setup code; false when the address is over its limit.</summary>
    public bool TryAcquireSetupCode(string clientIp)
    {
        lock (_gate)
        {
            DateTimeOffset now = time.GetUtcNow();
            Sweep(now);
            return Count("setup|" + clientIp, now) <= SETUP_CODE_PER_IP;
        }
    }

    private int Count(string key, DateTimeOffset now)
    {
        _counters.TryGetValue(key, out Counter counter);
        if (counter.Count == 0 || now - counter.WindowStart >= _window)
        {
            counter = new Counter { WindowStart = now };
        }

        counter.Count++;
        _counters[key] = counter;
        return counter.Count;
    }

    // Drops finished windows now and then, so addresses that never come back don't pile up.
    private void Sweep(DateTimeOffset now)
    {
        if (now - _lastSweep < _window)
        {
            return;
        }

        _lastSweep = now;
        foreach (string key in _counters.Where(c => now - c.Value.WindowStart >= _window).Select(c => c.Key).ToList())
        {
            _counters.Remove(key);
        }
    }
}
