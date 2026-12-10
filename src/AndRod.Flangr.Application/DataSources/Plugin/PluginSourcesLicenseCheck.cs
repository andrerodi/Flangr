using AndRod.Flangr.Application.Licensing;
using AndRod.Flangr.Application.Persistence;
using AndRod.Flangr.Domain.DataSources.Plugin;
using AndRod.Flangr.Domain.Licensing;
using Ardalis.Result;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AndRod.Flangr.Application.DataSources.Plugin;

/// <summary>
/// Refuses a license that would switch off a plugin data source kind that still has sources. Nothing is deleted.
/// Kinds that are off already, or cannot be resolved, are skipped. A kind whose check throws counts as not covered,
/// so a faulty plugin can block an upload but never silently switch sources off.
/// </summary>
internal sealed class PluginSourcesLicenseCheck(
    DataSourceKinds kinds,
    IAppDbContext db,
    ILogger<PluginSourcesLicenseCheck> logger
) : ILicenseUploadCheck
{
    public async Task<Result> CheckAsync(string licenseText, InstallationId installation, CancellationToken ct)
    {
        List<(string DisplayName, int Count)> refused = [];
        foreach (DataSourceKind kind in kinds.All)
        {
            IDataSourceKindService? service = ServiceIfOn(kind.PluginType);
            if (service is null || CoveredBy(service, licenseText, installation))
            {
                continue;
            }

            int count = await db.DataSources.OfType<PluginDataSource>().CountAsync(s => s.PluginType == kind.PluginType, ct);
            if (count > 0)
            {
                refused.Add((service.DisplayName, count));
            }
        }

        if (refused.Count == 0)
        {
            return Result.Success();
        }

        return Result.Invalid(
            [
                .. refused
                    .OrderBy(r => r.DisplayName, StringComparer.Ordinal)
                    .Select(r => new ValidationError(
                        "License",
                        $"This license doesn't include {r.DisplayName}, which {r.Count} {(r.Count == 1 ? "source uses" : "sources use")}. "
                            + $"Delete them, or get a license that includes {r.DisplayName}."
                    )),
            ]
        );
    }

    /// <summary>The service of a kind that is on now; <c>null</c> if it is off or cannot be resolved.</summary>
    private IDataSourceKindService? ServiceIfOn(string pluginType)
    {
        if (!kinds.StateOf(pluginType).IsOn)
        {
            return null;
        }

        try
        {
            return kinds.Service(pluginType);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "The service of data source kind {PluginType} could not be resolved.", pluginType);
            return null;
        }
    }

    private bool CoveredBy(IDataSourceKindService service, string licenseText, InstallationId installation)
    {
        try
        {
            return service.IsOnWith(licenseText, installation.Value);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Data source kind {PluginType} failed to check the license.", service.PluginType);
            return false;
        }
    }
}
