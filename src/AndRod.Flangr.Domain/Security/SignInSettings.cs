using AndRod.Flangr.Base.Domain.Entities;
using AndRod.Flangr.Base.Domain.Events;
using AndRod.Flangr.Base.Domain.Identifiers;
using Ardalis.Result;
using Ardalis.Result.FluentValidation;
using FluentValidation.Results;
using Vogen;

namespace AndRod.Flangr.Domain.Security;

/// <summary>Identity of the <see cref="SignInSettings"/> aggregate.</summary>
[ValueObject<Guid>(conversions: Conversions.SystemTextJson)]
public readonly partial struct SignInSettingsId : IStronglyTypedId<SignInSettingsId, Guid>
{
    public static SignInSettingsId New() => From(Guid.CreateVersion7());

    private static Validation Validate(Guid input)
    {
        return input.Validate<SignInSettingsId>();
    }
}

/// <summary>How sign-in sessions behave: the session limits.</summary>
public sealed class SignInSettings : AggregateRoot<SignInSettingsId>
{
#pragma warning disable CS8618 // EF Core sets the settings during rehydration.
    private SignInSettings() { } // EF
#pragma warning restore CS8618

    private SignInSettings(SessionLimits sessionLimits)
        : base(SignInSettingsId.New())
    {
        SessionLimits = sessionLimits;
    }

    public SessionLimits SessionLimits { get; private set; }

    /// <summary>The default session limits.</summary>
    public static SignInSettings CreateDefault() => new(SessionLimits.Default);

    public Result UpdateSessionLimits(SessionLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);

        ValidationResult validation = SessionLimitsValidator.Instance.Validate(limits);
        if (!validation.IsValid)
        {
            return Result.Invalid(validation.AsErrors());
        }

        SessionLimits = limits;
        RaiseDomainEvent(new SignInSettingsChanged(Id));

        return Result.Success();
    }
}

/// <summary>Raised when any part of the <see cref="SignInSettings"/> changed.</summary>
public sealed record SignInSettingsChanged(SignInSettingsId Id) : DomainEvent;
