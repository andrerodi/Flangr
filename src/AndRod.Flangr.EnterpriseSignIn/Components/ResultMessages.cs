using Ardalis.Result;

namespace AndRod.Flangr.EnterpriseSignIn.Components;

/// <summary>How the plugin's pages show failed results, as the core's pages do.</summary>
internal static class ResultMessages
{
    /// <summary>The messages to show for a failed result, one per error.</summary>
    public static IReadOnlyList<string> Of(Ardalis.Result.IResult result)
    {
        IEnumerable<string> messages =
            result.Status == ResultStatus.Invalid ? result.ValidationErrors.Select(e => e.ErrorMessage) : result.Errors;

        string[] distinct = [.. messages.Where(m => !string.IsNullOrWhiteSpace(m)).Distinct()];

        return distinct.Length > 0 ? distinct : [$"The request failed ({result.Status})."];
    }
}
