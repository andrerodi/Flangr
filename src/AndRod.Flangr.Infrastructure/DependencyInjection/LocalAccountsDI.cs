using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Application.Users;
using AndRod.Flangr.Infrastructure.Persistence;
using AndRod.Flangr.Infrastructure.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AndRod.Flangr.Infrastructure.DependencyInjection;

public static class LocalAccountsDI
{
    /// <summary>
    /// Adds ASP.NET Core Identity for <see cref="LocalUser"/>s, stored in the <see cref="AppDbContext"/>:
    /// passwords of at least 12 characters without composition rules, a 5 minute lockout after 5 failed attempts,
    /// and Argon2id hashing. Needs <c>AddBase</c> (the Argon2 hasher) and the <see cref="AppDbContext"/>.
    /// </summary>
    public static IServiceCollection AddLocalAccounts(this IServiceCollection services)
    {
        services
            .AddIdentityCore<LocalUser>(options =>
            {
                options.Password.RequiredLength = 12;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
                options.Lockout.AllowedForNewUsers = true;
                options.User.RequireUniqueEmail = false;
            })
            .AddEntityFrameworkStores<AppDbContext>();

        // After AddIdentityCore, which registers its own hasher.
        services.AddScoped<IPasswordHasher<LocalUser>, Argon2IdentityPasswordHasher>();

        return services;
    }

    /// <summary>
    /// Adds the one-time setup code for the first administrator, kept in <paramref name="dataDirectory"/>. Call
    /// <see cref="SetupCodeFile.EnsureAsync"/> once the database is migrated.
    /// </summary>
    public static IServiceCollection AddSetupCode(this IServiceCollection services, string dataDirectory)
    {
        services.AddSingleton(sp => new SetupCodeFile(
            dataDirectory,
            sp.GetRequiredService<IServiceScopeFactory>(),
            sp.GetRequiredService<ILogger<SetupCodeFile>>(),
            sp.GetService<TimeProvider>() ?? TimeProvider.System
        ));
        services.AddSingleton<ISetupCode>(sp => sp.GetRequiredService<SetupCodeFile>());
        return services;
    }
}
