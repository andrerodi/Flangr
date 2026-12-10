using AndRod.Flangr.Domain.DataSources;
using AndRod.Flangr.Domain.DataTargets;
using AndRod.Flangr.Domain.Licensing;
using AndRod.Flangr.Domain.Routes;
using AndRod.Flangr.Domain.Security;
using Vogen;

namespace AndRod.Flangr.Infrastructure.Persistence;

/// <summary>
/// Marker class for Vogen: generates an EF Core value converter (and comparer) for each listed id,
/// plus <c>RegisterAllInVogenEfCoreConverters()</c>, which is called in
/// <see cref="AppDbContext.ConfigureConventions"/>. Add every new strongly typed id here.
/// </summary>
/// <remarks>Must live in a namespace; Vogen 8.0.7 generates invalid code for marker classes in the global namespace.</remarks>
[EfCoreConverter<DataSourceId>]
[EfCoreConverter<DataSourceConfigurationId>]
[EfCoreConverter<DataSourceVariableId>]
[EfCoreConverter<DataTargetId>]
[EfCoreConverter<DataTargetConfigurationId>]
[EfCoreConverter<RouteId>]
[EfCoreConverter<RouteSourceId>]
[EfCoreConverter<RouteTargetId>]
[EfCoreConverter<SignInSettingsId>]
[EfCoreConverter<InstallationId>]
internal sealed partial class VogenEfCoreConverters;
