using AndRod.Flangr.Application.Behaviors;
using AndRod.Flangr.Application.DataSources;
using AndRod.Flangr.Application.DataSources.Plugin;
using AndRod.Flangr.Application.DataTargets;
using AndRod.Flangr.Application.Health;
using AndRod.Flangr.Application.Licensing;
using AndRod.Flangr.Application.Routes.Running;
using AndRod.Flangr.Application.Security;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AndRod.Flangr.Application.DependencyInjection;

public static class DI
{
    /// <summary>
    /// Adds the application services: the mediator with all command and query handlers, and the
    /// providers for connectors and publishers. Protocol projects (e.g. OPC UA, MQTT) register the
    /// <see cref="IDataSourceConnectorFactory"/> and <see cref="IDataTargetPublisherFactory"/> implementations;
    /// Infrastructure registers the <see cref="Persistence.IAppDbContext"/> the handlers use.
    /// </summary>
    public static IServiceCollection AddApplicationServices(this IServiceCollection services)
    {
        services.TryAddSingleton<DataSourceConnectorProvider>();
        services.TryAddSingleton<DataTargetPublisherProvider>();
        // The kinds plugins add with AddDataSourceKind; scoped, as their services are.
        services.TryAddScoped<DataSourceKinds>();
        services.TryAddSingleton<IDataSourceKindAvailability, AlwaysAvailable>();
        services.AddScoped<ILicenseUploadCheck, PluginSourcesLicenseCheck>();

        // Registers IMeterFactory unless the host already did; does nothing the second time.
        services.AddMetrics();
        services.TryAddSingleton<MediatorMetrics>();

        // One per scope; the host sets the user when the scope starts.
        services.TryAddSingleton<SignInSettingsCache>();
        services.TryAddScoped<CurrentUserAccessor>();
        services.TryAddScoped<ICurrentUser>(sp => sp.GetRequiredService<CurrentUserAccessor>());
        services.TryAddScoped<PasswordSignIn>();

        // The license state, cached across requests; Infrastructure registers the ILicenseVerifier it uses.
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<LicenseService>();
        services.TryAddSingleton<ILicense>(sp => sp.GetRequiredService<LicenseService>());
        // Creates the installation at start, before requests are served.
        services.AddHostedService<InstallationHousekeeping>();

        services.AddValidatorsFromAssemblyContaining<DataTargetPublisherProvider>(includeInternalTypes: true);

        // Read by the source generator at compile time, so the values must be literals.
        // Scoped: handlers use IAppDbContext, which is scoped to the request.
        services.AddMediator(options =>
        {
            options.ServiceLifetime = ServiceLifetime.Scoped;
            // The span first, so everything after runs inside it; then logging, so it sees how the whole pipeline
            // ended; then authorization, so refused messages do no work; then validation, so invalid commands never open a transaction; only commands get one.
            options.PipelineBehaviors =
            [
                typeof(ActivityBehavior<,>),
                typeof(LoggingBehavior<,>),
                typeof(AuthorizationBehavior<,>),
                typeof(ValidationBehavior<,>),
                typeof(TransactionBehavior<,>),
            ];
        });

        return services;
    }

    /// <summary>
    /// Runs all configured routes in the background (see <see cref="RouteRunner"/>). Requires
    /// <see cref="AddApplicationServices"/>, a registered <see cref="Persistence.IAppDbContext"/> and a host
    /// that starts hosted services.
    /// </summary>
    public static IServiceCollection AddRouteRunner(
        this IServiceCollection services,
        Action<RouteRunnerOptions>? configure = null
    )
    {
        services
            .AddOptions<RouteRunnerOptions>()
            .Configure(o => configure?.Invoke(o))
            .Validate(o => o.ReloadInterval > TimeSpan.Zero, "RouteRunner:ReloadInterval must be positive.")
            .Validate(
                o => o.RetryDelay > TimeSpan.Zero && o.MaxRetryDelay >= o.RetryDelay,
                "RouteRunner:RetryDelay must be positive and not exceed RouteRunner:MaxRetryDelay."
            )
            .Validate(o => o.BufferCapacity > 0, "RouteRunner:BufferCapacity must be positive.")
            .Validate(o => o.MaxBatchSize > 0, "RouteRunner:MaxBatchSize must be positive.")
            .ValidateOnStart();

        services.TryAddSingleton<RouteMetrics>();
        services.AddHostedService<RouteRunner>();

        return services;
    }

    /// <summary>
    /// Checks every data source and data target in the background (see <see cref="PartnerHealthMonitor"/>) and
    /// registers the <see cref="PartnerHealthChecker"/> that holds the latest results. Requires
    /// <see cref="AddApplicationServices"/>, a registered <see cref="Persistence.IAppDbContext"/> and a host that
    /// starts hosted services. Add <see cref="PartnersHealthCheck"/> to ASP.NET Core health checks to report them.
    /// </summary>
    public static IServiceCollection AddPartnerHealthMonitor(
        this IServiceCollection services,
        Action<PartnerHealthOptions>? configure = null
    )
    {
        services
            .AddOptions<PartnerHealthOptions>()
            .Configure(o => configure?.Invoke(o))
            .Validate(o => o.Interval > TimeSpan.Zero, "PartnerHealth:Interval must be positive.")
            .Validate(o => o.Timeout > TimeSpan.Zero, "PartnerHealth:Timeout must be positive.")
            .Validate(o => o.MaxConcurrentChecks > 0, "PartnerHealth:MaxConcurrentChecks must be positive.")
            .ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<PartnerHealthChecker>();
        services.AddHostedService<PartnerHealthMonitor>();

        return services;
    }
}
