using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.Licensing;
using AndRod.Flangr.Domain.Security;
using Ardalis.Result;
using Mediator;

namespace AndRod.Flangr.Application.Licensing.GetLicenseOverview;

/// <summary>The license state for the license page.</summary>
[RequiresRole(Role.Viewer)]
public sealed record GetLicenseOverviewQuery : IQuery<Result<LicenseOverview>>;

/// <param name="UpdatesEnded">
/// Whether a valid license's last day of included updates is before today (UTC). Its features keep working in the
/// versions built until then.
/// </param>
public sealed record LicenseOverview(LicenseInfo License, bool UpdatesEnded);

internal sealed class GetLicenseOverviewQueryHandler(ILicense license, TimeProvider time)
    : IQueryHandler<GetLicenseOverviewQuery, Result<LicenseOverview>>
{
    public async ValueTask<Result<LicenseOverview>> Handle(
        GetLicenseOverviewQuery query,
        CancellationToken cancellationToken
    )
    {
        LicenseInfo info = await license.GetAsync(cancellationToken);

        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        bool updatesEnded = info is { Status: LicenseStatus.Valid, UpdatesUntil: { } until } && until < today;

        return new LicenseOverview(info, updatesEnded);
    }
}
