using AndRod.Flangr.Domain.DataSources;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace AndRod.Flangr.Domain.DependencyInjection;

public static class DI
{
    public static IServiceCollection AddDomainServices(this IServiceCollection services)
    {
        // Add validators
        services.AddValidatorsFromAssemblyContaining<DataSourceValidator>(includeInternalTypes: true);

        return services;
    }
}
