using AndRod.Flangr.Domain.Licensing;
using Ardalis.Result;

namespace AndRod.Flangr.Application.Licensing;

/// <summary>
/// A check a verified license passes before it is stored, e.g. that it still covers what is in use. Discovered through
/// DI as <c>IEnumerable&lt;ILicenseUploadCheck&gt;</c>, as the mediator does not see plugin assemblies.
/// </summary>
public interface ILicenseUploadCheck
{
    /// <returns>Success, or <see cref="ResultStatus.Invalid"/> with the reasons to refuse the license.</returns>
    Task<Result> CheckAsync(string licenseText, InstallationId installation, CancellationToken ct);
}
