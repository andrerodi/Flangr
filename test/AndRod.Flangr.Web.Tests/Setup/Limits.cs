using AndRod.Flangr.Web.Testing;
using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.Application.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AndRod.Flangr.Web.Tests.Setup;

/// <summary>Sets the session limits of the running application the way the settings page does: database, then cache.</summary>
public static class Limits
{
    public static void Set(AppFactory factory, SessionLimits limits)
    {
        using (IServiceScope scope = factory.Services.CreateScope())
        {
            IAppDbContext db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
            SignInSettings settings = db.SignInSettings.First();
            Assert.True(settings.UpdateSessionLimits(limits).IsSuccess);
            db.SaveChangesAsync().GetAwaiter().GetResult();
        }

        factory.Services.GetRequiredService<SignInSettingsCache>().LoadAsync().GetAwaiter().GetResult();
    }
}
