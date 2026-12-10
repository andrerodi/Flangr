using AndRod.Flangr.Domain.Licensing;
using AndRod.Flangr.Licensing;
using AndRod.Flangr.LicenseGen.App;
using Ardalis.Result;

namespace AndRod.Flangr.Licensing.Tests;

public sealed class LicenseDeskTests : IDisposable
{
    private const string Passphrase = "correct horse";
    private static readonly DateOnly Today = new(2026, 12, 8);
    private static readonly Guid Installation = Guid.Parse("3f2b8c1e-0d4a-4b7e-9c55-1a2b3c4d5e6f");

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "license-desk-" + Guid.NewGuid().ToString("N"));
    private readonly LicenseDesk _desk = new(() => Today);

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private IssueForm ValidForm() =>
        new()
        {
            Customer = "ACME GmbH",
            Email = "info@acme.test",
            InstallationId = Installation.ToString(),
            UpdatesUntil = new DateTime(2027, 12, 31),
            Passphrase = Passphrase,
        };

    [Fact]
    public void MakeKeys_NewFolder_WritesBothKeysAndReturnsPublicKey()
    {
        Result<string> made = _desk.MakeKeys(_folder, Passphrase, Passphrase);

        Assert.True(made.IsSuccess);
        Assert.Equal(File.ReadAllText(Path.Combine(_folder, "public.key")), made.Value);
        Assert.True(File.Exists(Path.Combine(_folder, "private.key")));
        Assert.Equal(new KeyFolderState(HasPrivateKey: true, PublicKey: made.Value), _desk.Inspect(_folder));
    }

    [Fact]
    public void MakeKeys_KeysAlreadyThere_RefusesAndKeepsThem()
    {
        _desk.MakeKeys(_folder, Passphrase, Passphrase);
        string before = File.ReadAllText(Path.Combine(_folder, "private.key"));

        Result<string> again = _desk.MakeKeys(_folder, Passphrase, Passphrase);

        Assert.Equal(ResultStatus.Invalid, again.Status);
        Assert.Equal(before, File.ReadAllText(Path.Combine(_folder, "private.key")));
    }

    [Theory]
    [InlineData("", "", "The passphrase must not be empty.")]
    [InlineData("one", "two", "The passphrases differ.")]
    public void MakeKeys_BadPassphrase_IsInvalidAndWritesNothing(string passphrase, string repeat, string message)
    {
        Result<string> made = _desk.MakeKeys(_folder, passphrase, repeat);

        Assert.Equal(message, Assert.Single(made.ValidationErrors).ErrorMessage);
        Assert.False(Directory.Exists(_folder));
    }

    [Fact]
    public void Inspect_MissingFolder_HasNoKeys()
    {
        Assert.Equal(new KeyFolderState(false, null), _desk.Inspect(_folder));
        Assert.Equal(new KeyFolderState(false, null), _desk.Inspect("  "));
    }

    [Fact]
    public void Issue_ValidForm_SignsALicenseThatVerifiesWithTheFeatures()
    {
        string publicKey = _desk.MakeKeys(_folder, Passphrase, Passphrase).Value;

        Result<IssuedLicense> issued = _desk.Issue(ValidForm(), _folder);

        Assert.True(issued.IsSuccess, string.Join(", ", issued.ValidationErrors.Select(e => e.ErrorMessage)));
        Assert.Equal("acme-gmbh-2027-12-31.lic", issued.Value.FileName);
        Assert.Equal(new DateOnly(2027, 12, 31), issued.Value.UpdatesUntil);
        Assert.True(issued.Value.Features.SetEquals([LicenseFeatures.EnterpriseSignIn]));
        LicenseVerification check = LicenseFile.Verify(issued.Value.Text, publicKey, Installation);
        Assert.Equal(LicenseStatus.Valid, check.Status);
        Assert.Equal("ACME GmbH", check.Customer);
        Assert.True(check.Features.SetEquals([LicenseFeatures.EnterpriseSignIn]));
        Assert.Equal(new DateOnly(2027, 12, 31), check.UpdatesUntil);
    }

    [Fact]
    public void Issue_WrongPassphrase_IsInvalid()
    {
        _desk.MakeKeys(_folder, Passphrase, Passphrase);
        IssueForm form = ValidForm();
        form.Passphrase = "wrong";

        Result<IssuedLicense> issued = _desk.Issue(form, _folder);

        Assert.Equal(
            "Could not sign the license; the passphrase is probably wrong.",
            Assert.Single(issued.ValidationErrors).ErrorMessage
        );
    }

    [Fact]
    public void Issue_NoPrivateKeyInFolder_IsInvalid()
    {
        Result<IssuedLicense> issued = _desk.Issue(ValidForm(), _folder);

        Assert.Equal(
            "There is no private.key in the key folder.",
            Assert.Single(issued.ValidationErrors).ErrorMessage
        );
    }

    [Fact]
    public void Issue_BadFields_ListsEveryProblem()
    {
        _desk.MakeKeys(_folder, Passphrase, Passphrase);
        var form = new IssueForm
        {
            Customer = " ",
            Email = "not-an-email",
            InstallationId = "abc",
            UpdatesUntil = new DateTime(2026, 12, 7),
            Features = [],
            Passphrase = "",
        };

        Result<IssuedLicense> issued = _desk.Issue(form, _folder);

        Assert.Equal(
            [
                nameof(IssueForm.Customer),
                nameof(IssueForm.Email),
                nameof(IssueForm.InstallationId),
                nameof(IssueForm.UpdatesUntil),
                nameof(IssueForm.Features),
                nameof(IssueForm.Passphrase),
            ],
            issued.ValidationErrors.Select(e => e.Identifier)
        );
    }

    [Fact]
    public void Issue_UpdatesUntilToday_IsAllowed()
    {
        _desk.MakeKeys(_folder, Passphrase, Passphrase);
        IssueForm form = ValidForm();
        form.UpdatesUntil = Today.ToDateTime(TimeOnly.MinValue);
        form.Email = null;

        Assert.True(_desk.Issue(form, _folder).IsSuccess);
    }

    [Fact]
    public void Issue_FeatureNotAvailable_IsInvalid()
    {
        _desk.MakeKeys(_folder, Passphrase, Passphrase);
        IssueForm form = ValidForm();
        form.Features = [LicenseFeatures.EnterpriseSignIn, LicenseFeatures.Audit];

        Result<IssuedLicense> issued = _desk.Issue(form, _folder);

        Assert.Equal(nameof(IssueForm.Features), Assert.Single(issued.ValidationErrors).Identifier);
    }

    [Fact]
    public void Validator_Messages()
    {
        var validator = new IssueFormValidator(() => Today);

        Assert.Equal(
            ["Pick the last day of included updates.", "Pick at least one Pro feature."],
            validator
                .Validate(new IssueForm { UpdatesUntil = null, Features = [] })
                .Errors.Where(e => e.PropertyName is nameof(IssueForm.UpdatesUntil) or nameof(IssueForm.Features))
                .Select(e => e.ErrorMessage)
        );
        Assert.Equal(
            "The last day of included updates must not be in the past.",
            Assert.Single(
                validator.Validate(new IssueForm { UpdatesUntil = new DateTime(2026, 12, 7) }).Errors,
                e => e.PropertyName == nameof(IssueForm.UpdatesUntil)
            ).ErrorMessage
        );
    }

    [Theory]
    [InlineData("Müller & Söhne", "m-ller-s-hne-2027-12-31.lic")]
    [InlineData("***", "license-2027-12-31.lic")]
    public void FileNameFor_OddCustomerNames_GivesASafeName(string customer, string expected)
    {
        Assert.Equal(expected, LicenseDesk.FileNameFor(customer, new DateOnly(2027, 12, 31)));
    }
}
