using AndRod.Flangr.Domain.Licensing;

namespace AndRod.Flangr.Domain.Tests.Licensing;

public class InstallationTests
{
    [Fact]
    public void Create_HasNoLicense()
    {
        var installation = Installation.Create();

        Assert.Null(installation.LicenseText);
    }

    [Fact]
    public void StoreLicense_KeepsText()
    {
        var installation = Installation.Create();

        installation.StoreLicense("<License/>");

        Assert.Equal("<License/>", installation.LicenseText);
    }

    [Fact]
    public void StoreLicense_RaisesLicenseStored()
    {
        var installation = Installation.Create();

        installation.StoreLicense("<License/>");

        var stored = Assert.IsType<LicenseStored>(Assert.Single(installation.DequeueDomainEvents()));
        Assert.Equal(installation.Id, stored.Id);
    }
}
