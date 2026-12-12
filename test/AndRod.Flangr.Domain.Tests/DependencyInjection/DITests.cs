using AndRod.Flangr.Base.DependencyInjection;
using AndRod.Flangr.Domain.DataSources.OpcUa;
using AndRod.Flangr.Domain.DependencyInjection;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace AndRod.Flangr.Domain.Tests.DependencyInjection;

public class DITests
{
    [Fact]
    public void AddDomainServices_ResolvesOpcUaEndpointSourceValidator()
    {
        using ServiceProvider provider = new ServiceCollection().AddBase().AddDomainServices().BuildServiceProvider();
        using IServiceScope scope = provider.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetService<IValidator<OpcUaDataSource>>());
    }
}
