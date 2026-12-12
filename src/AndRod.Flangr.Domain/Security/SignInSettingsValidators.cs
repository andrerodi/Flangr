using FluentValidation;

namespace AndRod.Flangr.Domain.Security;

internal sealed class SessionLimitsValidator : AbstractValidator<SessionLimits>
{
    public static readonly SessionLimitsValidator Instance = new();

    public SessionLimitsValidator()
    {
        RuleFor(x => x.IdleTimeout)
            .Must(t => t is null || (t >= TimeSpan.FromMinutes(5) && t <= TimeSpan.FromDays(7)))
            .WithMessage("Idle timeout must be between 5 minutes and 7 days, or off.");

        RuleFor(x => x.MaxSessionLength)
            .Must(t => t is null || (t >= TimeSpan.FromMinutes(15) && t <= TimeSpan.FromDays(30)))
            .WithMessage("Maximum session length must be between 15 minutes and 30 days, or off.");
    }
}
