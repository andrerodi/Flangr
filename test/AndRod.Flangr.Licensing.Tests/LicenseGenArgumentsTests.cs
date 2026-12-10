using AndRod.Flangr.Domain.Licensing;
using AndRod.Flangr.LicenseGen;
using Ardalis.Result;

namespace AndRod.Flangr.Licensing.Tests;

public sealed class LicenseGenArgumentsTests
{
    private static readonly Guid Installation = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");

    private static readonly string[] Base =
    [
        "--key",
        "private.key",
        "--customer",
        "ACME",
        "--email",
        "a@acme.test",
        "--installation",
        Installation.ToString(),
        "--updates-until",
        "2027-12-31",
        "--out",
        "acme.lic",
    ];

    private static string[] Args(params string[] more) => [.. Base, .. more];

    private static string[] Without(string option, string[] args)
    {
        int i = Array.IndexOf(args, option);
        return [.. args[..i], .. args[(i + 2)..]];
    }

    private static string Errors<T>(Result<T> result) =>
        string.Join(" | ", result.ValidationErrors.Select(e => e.ErrorMessage));

    [Fact]
    public void ParseCreate_AllArguments_BuildsTheRequest()
    {
        var result = LicenseGenArguments.ParseCreate(Args("--feature", "EnterpriseSignIn"));

        Assert.True(result.IsSuccess, Errors(result));
        Assert.Equal("ACME", result.Value.Request.Customer);
        Assert.Equal("a@acme.test", result.Value.Request.Email);
        Assert.Equal(Installation, result.Value.Request.InstallationId);
        Assert.Equal("private.key", result.Value.KeyPath);
        Assert.Equal("acme.lic", result.Value.OutPath);
    }

    [Fact]
    public void Create_ParsesRepeatedFeatures()
    {
        // Matched ignoring case; the license gets the catalog's spelling, once.
        var result = LicenseGenArguments.ParseCreate(
            Args("--feature", "EnterpriseSignIn", "--feature", "enterprisesignin")
        );

        Assert.True(result.IsSuccess, Errors(result));
        Assert.Equal([LicenseFeatures.EnterpriseSignIn], result.Value.Request.Features);
    }

    [Fact]
    public void Create_RequiresAFeature()
    {
        var result = LicenseGenArguments.ParseCreate(Args());

        Assert.Equal(ResultStatus.Invalid, result.Status);
        Assert.Contains("--feature is required.", Errors(result));
    }

    [Fact]
    public void Create_RefusesUnknownFeature()
    {
        var result = LicenseGenArguments.ParseCreate(Args("--feature", "EnterpriseSignIn", "--feature", "Foo"));

        Assert.Equal(ResultStatus.Invalid, result.Status);
        Assert.Equal("Unknown or unavailable feature 'Foo'. Available: EnterpriseSignIn, S7Plus.", Errors(result));
    }

    [Fact]
    public void Create_RefusesUnavailableFeature()
    {
        var result = LicenseGenArguments.ParseCreate(Args("--feature", "Audit"));

        Assert.Equal(ResultStatus.Invalid, result.Status);
        Assert.Equal("Unknown or unavailable feature 'Audit'. Available: EnterpriseSignIn, S7Plus.", Errors(result));
    }

    [Fact]
    public void Create_ParsesUpdatesUntil()
    {
        var result = LicenseGenArguments.ParseCreate(Args("--feature", "EnterpriseSignIn"));

        Assert.True(result.IsSuccess, Errors(result));
        Assert.Equal(new DateOnly(2027, 12, 31), result.Value.Request.UpdatesUntil);
        Assert.Equal(
            ResultStatus.Invalid,
            LicenseGenArguments.ParseCreate(Args("--feature", "EnterpriseSignIn", "--updates-until", "31.12.2027")).Status
        );
    }

    [Fact]
    public void ParseCreate_EmailIsOptional()
    {
        var result = LicenseGenArguments.ParseCreate(Without("--email", Args("--feature", "EnterpriseSignIn")));

        Assert.True(result.IsSuccess, Errors(result));
        Assert.Null(result.Value.Request.Email);
    }

    [Fact]
    public void ParseCreate_MissingOrBad_ReturnsInvalid()
    {
        string[] noInstallation = Without("--installation", Args("--feature", "EnterpriseSignIn"));
        string[] noUpdatesUntil = Without("--updates-until", Args("--feature", "EnterpriseSignIn"));

        Assert.Equal(ResultStatus.Invalid, LicenseGenArguments.ParseCreate(noInstallation).Status);
        Assert.Equal(ResultStatus.Invalid, LicenseGenArguments.ParseCreate(noUpdatesUntil).Status);
        Assert.Equal(
            ResultStatus.Invalid,
            LicenseGenArguments.ParseCreate(Args("--feature", "EnterpriseSignIn", "--max-tags", "5")).Status
        );
        Assert.Equal(
            ResultStatus.Invalid,
            LicenseGenArguments.ParseCreate(Args("--feature", "EnterpriseSignIn", "--expires", "2027-12-31")).Status
        );
    }
}
