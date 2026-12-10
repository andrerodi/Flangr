using AndRod.Flangr.Domain.Licensing;
using FluentValidation;

namespace AndRod.Flangr.LicenseGen.App;

/// <summary>What the "New license" form collects.</summary>
public sealed class IssueForm
{
    public string Customer { get; set; } = "";

    public string? Email { get; set; }

    public string InstallationId { get; set; } = "";

    /// <summary>The last day of included updates: versions built until then unlock the features, forever.</summary>
    public DateTime? UpdatesUntil { get; set; }

    /// <summary>The Pro features the license unlocks, by <see cref="LicenseFeatureInfo.Name"/>.</summary>
    public HashSet<string> Features { get; set; } = [LicenseFeatures.EnterpriseSignIn];

    public string Passphrase { get; set; } = "";
}

public sealed class IssueFormValidator : AbstractValidator<IssueForm>
{
    public IssueFormValidator(Func<DateOnly> today)
    {
        RuleFor(f => f.Customer).Must(c => !string.IsNullOrWhiteSpace(c)).WithMessage("Enter the customer's name.");
        RuleFor(f => f.Email)
            .EmailAddress()
            .WithMessage("This is not an email address.")
            .When(f => !string.IsNullOrWhiteSpace(f.Email));
        RuleFor(f => f.InstallationId)
            .Must(id => Guid.TryParse(id?.Trim(), out _))
            .WithMessage("Paste the installation ID from Settings > License (it looks like 3f2b8c1e-0d4a-…).");
        RuleFor(f => f.UpdatesUntil)
            .NotNull()
            .WithMessage("Pick the last day of included updates.")
            .Must(d => d is null || DateOnly.FromDateTime(d.Value) >= today())
            .WithMessage("The last day of included updates must not be in the past.");
        RuleFor(f => f.Features)
            .NotEmpty()
            .WithMessage("Pick at least one Pro feature.")
            .Must(names => names.All(n => LicenseFeatures.Find(n) is { Available: true }))
            .WithMessage("Only Pro features that are available can be licensed.");
        RuleFor(f => f.Passphrase).NotEmpty().WithMessage("Enter the passphrase of the private key.");
    }

    /// <summary>Checks one field for MudBlazor's <c>Validation</c> parameter.</summary>
    public Func<object, string, Task<IEnumerable<string>>> ValidateValue =>
        async (model, propertyName) =>
        {
            var result = await ValidateAsync(
                ValidationContext<IssueForm>.CreateWithOptions((IssueForm)model, x => x.IncludeProperties(propertyName))
            );
            return result.IsValid ? [] : result.Errors.Select(e => e.ErrorMessage);
        };
}
