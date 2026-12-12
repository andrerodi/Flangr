using AndRod.Flangr.Base.Domain.ValueObjects;
using AndRod.Flangr.Domain.Security;
using AndRod.Flangr.EnterpriseSignIn.Settings;
using Ardalis.Result;

namespace AndRod.Flangr.EnterpriseSignIn.Tests.Settings;

public class EnterpriseSettingsTests
{
    private static ActiveDirectorySettings ValidAd =>
        new(
            true,
            "dc.local",
            636,
            DirectorySecurity.Ldaps,
            "DC=corp",
            "svc",
            Secret.Empty,
            [new GroupRoleMapping("OT-Admins", Role.Admin)]
        );

    [Fact]
    public void CreateDefault_HasEverythingOff()
    {
        EnterpriseSignInSettings settings = EnterpriseSignInSettings.CreateDefault();

        Assert.True(settings.Id.IsInitialized());
        Assert.False(settings.ActiveDirectory.Enabled);
        Assert.False(settings.Oidc.Enabled);
        Assert.Equal("groups", settings.Oidc.RoleClaim);
    }

    [Fact]
    public void UpdateActiveDirectory_Enabled_RequiresHostSearchBaseServiceAccountAndAMapping()
    {
        EnterpriseSignInSettings settings = EnterpriseSignInSettings.CreateDefault();
        ActiveDirectorySettings before = settings.ActiveDirectory;

        Result result = settings.UpdateActiveDirectory(ActiveDirectorySettings.Disabled with { Enabled = true });

        Assert.Equal(ResultStatus.Invalid, result.Status);
        Assert.Equal(4, result.ValidationErrors.Count());
        Assert.Same(before, settings.ActiveDirectory);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(65536)]
    public void UpdateActiveDirectory_PortOutOfRange_IsInvalid(int port)
    {
        EnterpriseSignInSettings settings = EnterpriseSignInSettings.CreateDefault();

        Result result = settings.UpdateActiveDirectory(ValidAd with { Port = port });

        Assert.Equal(ResultStatus.Invalid, result.Status);
    }

    [Fact]
    public void UpdateActiveDirectory_DuplicateOrEmptyGroup_IsInvalid()
    {
        EnterpriseSignInSettings settings = EnterpriseSignInSettings.CreateDefault();

        Assert.Equal(
            ResultStatus.Invalid,
            settings
                .UpdateActiveDirectory(ValidAd with { Mappings = [new("A", Role.Viewer), new("a", Role.Admin)] })
                .Status
        );
        Assert.Equal(
            ResultStatus.Invalid,
            settings.UpdateActiveDirectory(ValidAd with { Mappings = [new("", Role.Viewer)] }).Status
        );
    }

    [Fact]
    public void UpdateActiveDirectory_Disabled_AcceptsEmptyFields()
    {
        EnterpriseSignInSettings settings = EnterpriseSignInSettings.CreateDefault();

        Assert.True(settings.UpdateActiveDirectory(ActiveDirectorySettings.Disabled).IsSuccess);
    }

    [Theory]
    [InlineData("http://idp", false)]
    [InlineData("idp", false)]
    [InlineData("https://idp/realms/x", true)]
    public void UpdateOidc_Enabled_RequiresAnAbsoluteHttpsAuthority(string authority, bool valid)
    {
        EnterpriseSignInSettings settings = EnterpriseSignInSettings.CreateDefault();

        Result result = settings.UpdateOidc(
            OidcSettings.Disabled with
            {
                Enabled = true,
                Authority = authority,
                ClientId = "app",
                Mappings = [new("g", Role.Viewer)],
            }
        );

        Assert.Equal(valid, result.IsSuccess);
        if (!valid)
        {
            Assert.Equal(ResultStatus.Invalid, result.Status);
        }
    }

    [Fact]
    public void UpdateActiveDirectory_Valid_ReplacesTheSettings()
    {
        EnterpriseSignInSettings settings = EnterpriseSignInSettings.CreateDefault();

        ActiveDirectorySettings valid = ValidAd;

        Assert.True(settings.UpdateActiveDirectory(valid).IsSuccess);

        Assert.Same(valid, settings.ActiveDirectory);
    }

    [Fact]
    public void UpdateOidc_Enabled_RequiresClientIdRoleClaimAndAMapping()
    {
        EnterpriseSignInSettings settings = EnterpriseSignInSettings.CreateDefault();

        Result result = settings.UpdateOidc(
            OidcSettings.Disabled with
            {
                Enabled = true,
                Authority = "https://idp",
                RoleClaim = "",
            }
        );

        Assert.Equal(ResultStatus.Invalid, result.Status);
        Assert.Equal(3, result.ValidationErrors.Count());
        Assert.False(settings.Oidc.Enabled);

        Assert.True(
            settings
                .UpdateOidc(
                    OidcSettings.Disabled with
                    {
                        Enabled = true,
                        Authority = "https://idp",
                        ClientId = "app",
                        Mappings = [new("g", Role.Viewer)],
                    }
                )
                .IsSuccess
        );
    }

    [Fact]
    public void UpdateActiveDirectory_GroupWithSurroundingSpaces_IsInvalid()
    {
        EnterpriseSignInSettings settings = EnterpriseSignInSettings.CreateDefault();

        Result result = settings.UpdateActiveDirectory(ValidAd with { Mappings = [new(" OT-Admins", Role.Admin)] });

        Assert.Equal(ResultStatus.Invalid, result.Status);
        Assert.Contains(result.ValidationErrors, e => e.ErrorMessage == "Group must not start or end with spaces.");
    }
}
