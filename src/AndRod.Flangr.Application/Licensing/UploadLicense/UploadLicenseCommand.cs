using AndRod.Flangr.Application.Persistence;
using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.Licensing;
using AndRod.Flangr.Domain.Security;
using Ardalis.Result;
using Mediator;

namespace AndRod.Flangr.Application.Licensing.UploadLicense;

/// <summary>Stores a license file, if it is valid for this installation; otherwise the stored one stays.</summary>
[RequiresRole(Role.Admin)]
public sealed record UploadLicenseCommand(string LicenseText) : ICommand<Result<LicenseInfo>>;

internal sealed class UploadLicenseCommandHandler(
    IAppDbContext db,
    ILicenseVerifier verifier,
    IEnumerable<ILicenseUploadCheck> checks
)
    : ICommandHandler<UploadLicenseCommand, Result<LicenseInfo>>
{
    public async ValueTask<Result<LicenseInfo>> Handle(UploadLicenseCommand command, CancellationToken cancellationToken)
    {
        // Created at start by InstallationHousekeeping, before requests are served.
        Installation? installation = await db.Installations.ThisInstallationAsync(cancellationToken);
        if (installation is null)
        {
            return Result<LicenseInfo>.Error("The installation is not set up yet. Try again in a moment.");
        }

        LicenseVerification verification = verifier.Verify(command.LicenseText, installation.Id);
        if (verification.Status != LicenseStatus.Valid)
        {
            return Result<LicenseInfo>.Invalid(
                new ValidationError("License", verification.Reason ?? "The license is not valid.")
            );
        }

        List<ValidationError> refusals = [];
        foreach (ILicenseUploadCheck check in checks)
        {
            Result checkResult = await check.CheckAsync(command.LicenseText, installation.Id, cancellationToken);
            if (!checkResult.IsSuccess && checkResult.Status != ResultStatus.Invalid)
            {
                return checkResult;
            }

            refusals.AddRange(checkResult.ValidationErrors);
        }

        if (refusals.Count > 0)
        {
            return Result<LicenseInfo>.Invalid(refusals);
        }

        installation.StoreLicense(command.LicenseText);
        // The cached state is dropped once this commits (see InvalidateLicenseOnStored).
        Result saved = await db.SaveAsync(cancellationToken);
        if (!saved.IsSuccess)
        {
            return saved;
        }

        return LicenseInfo.From(verification, installation.Id);
    }
}
