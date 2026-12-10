using AndRod.Flangr.Base.Domain.Entities;
using AndRod.Flangr.Base.Domain.Events;
using AndRod.Flangr.Base.Domain.Identifiers;
using Vogen;

namespace AndRod.Flangr.Domain.Licensing;

/// <summary>Identity of the <see cref="Installation"/> aggregate.</summary>
[ValueObject<Guid>(conversions: Conversions.SystemTextJson)]
public readonly partial struct InstallationId : IStronglyTypedId<InstallationId, Guid>
{
    public static InstallationId New() => From(Guid.CreateVersion7());

    private static Validation Validate(Guid input)
    {
        return input.Validate<InstallationId>();
    }
}

/// <summary>This installation and its stored license.</summary>
public sealed class Installation : AggregateRoot<InstallationId>
{
    private Installation() { } // EF

    private Installation(InstallationId id)
        : base(id) { }

    /// <summary>The stored license file, or <c>null</c> if none was installed.</summary>
    public string? LicenseText { get; private set; }

    public static Installation Create() => new(InstallationId.New());

    public void StoreLicense(string licenseText)
    {
        ArgumentNullException.ThrowIfNull(licenseText);

        LicenseText = licenseText;
        RaiseDomainEvent(new LicenseStored(Id));
    }
}

/// <summary>Raised when a license was stored on the <see cref="Installation"/>.</summary>
public sealed record LicenseStored(InstallationId Id) : DomainEvent;
