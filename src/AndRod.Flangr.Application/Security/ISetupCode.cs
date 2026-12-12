namespace AndRod.Flangr.Application.Security;

/// <summary>
/// The one-time code that allows creating the first administrator of a fresh install. It exists only while no
/// enabled administrator does.
/// </summary>
public interface ISetupCode
{
    /// <summary>Whether a code is waiting to be used.</summary>
    bool IsActive { get; }

    /// <summary>Whether <paramref name="code"/> is the current code, ignoring case and dashes. Always false when inactive.</summary>
    bool Matches(string code);

    /// <summary>Uses the code up: it stops matching. The caller deletes the stored <see cref="PendingSetupCode"/>.</summary>
    void Consume();
}
