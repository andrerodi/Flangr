using AndRod.Flangr.Base.Domain.Events;
using Ardalis.Result;
using AndRod.Flangr.Domain.Security;

namespace AndRod.Flangr.Domain.Tests.Security;

public class SignInSettingsTests
{
    [Fact]
    public void CreateDefault_HasDefaultLimits()
    {
        SignInSettings settings = SignInSettings.CreateDefault();

        Assert.True(settings.Id.IsInitialized());
        Assert.Equal(SessionLimits.Default, settings.SessionLimits);
    }

    [Theory]
    [InlineData(4, null, false)]
    [InlineData(7 * 24 * 60 + 1, null, false)]
    [InlineData(5, null, true)]
    [InlineData(null, 14, false)]
    [InlineData(null, 30 * 24 * 60 + 1, false)]
    [InlineData(null, 15, true)]
    [InlineData(null, null, true)]
    public void UpdateSessionLimits_Bounds(int? idleMinutes, int? maxMinutes, bool valid)
    {
        SignInSettings settings = SignInSettings.CreateDefault();
        SessionLimits limits = new(
            idleMinutes is { } i ? TimeSpan.FromMinutes(i) : null,
            maxMinutes is { } m ? TimeSpan.FromMinutes(m) : null);

        Result result = settings.UpdateSessionLimits(limits);

        Assert.Equal(valid, result.IsSuccess);
        Assert.Equal(valid ? limits : SessionLimits.Default, settings.SessionLimits);
    }

    [Fact]
    public void Update_Valid_RaisesSignInSettingsChanged()
    {
        SignInSettings settings = SignInSettings.CreateDefault();
        SessionLimits limits = new(TimeSpan.FromHours(1), null);

        settings.UpdateSessionLimits(limits);

        SignInSettingsChanged changed = Assert.IsType<SignInSettingsChanged>(
            Assert.Single(settings.DequeueDomainEvents()));
        Assert.Equal(settings.Id, changed.Id);
        Assert.Equal(limits, settings.SessionLimits);
    }

    [Fact]
    public void Update_Invalid_RaisesNothing()
    {
        SignInSettings settings = SignInSettings.CreateDefault();

        settings.UpdateSessionLimits(new SessionLimits(TimeSpan.FromMinutes(1), null));

        Assert.Empty(settings.DequeueDomainEvents());
    }
}
