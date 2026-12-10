namespace AndRod.Flangr.Domain.Security;

/// <summary>The outcome of checking a session against its <see cref="SessionLimits"/>.</summary>
public enum SessionVerdict
{
    Valid,
    IdleExpired,
    MaxLengthExpired,
}

/// <summary>How long a sign-in lasts. A null limit means that limit is off.</summary>
public sealed record SessionLimits(TimeSpan? IdleTimeout, TimeSpan? MaxSessionLength)
{
    /// <summary>8 hours idle, 24 hours in total.</summary>
    public static readonly SessionLimits Default = new(TimeSpan.FromHours(8), TimeSpan.FromHours(24));

    /// <summary>Checks a session. The maximum length wins when both limits are exceeded.</summary>
    public SessionVerdict Evaluate(DateTimeOffset signedInAt, DateTimeOffset lastActivity, DateTimeOffset now)
    {
        if (MaxSessionLength is { } max && now - signedInAt > max)
        {
            return SessionVerdict.MaxLengthExpired;
        }

        if (IdleTimeout is { } idle && now - lastActivity > idle)
        {
            return SessionVerdict.IdleExpired;
        }

        return SessionVerdict.Valid;
    }
}
