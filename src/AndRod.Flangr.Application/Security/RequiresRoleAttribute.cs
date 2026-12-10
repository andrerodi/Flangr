using AndRod.Flangr.Domain.Security;

namespace AndRod.Flangr.Application.Security;

/// <summary>The lowest role allowed to send the message. Every message needs this or <see cref="AnonymousAllowedAttribute"/>.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class RequiresRoleAttribute(Role minimum) : Attribute
{
    public Role Minimum { get; } = minimum;
}

/// <summary>The message may be sent without a signed-in user (e.g. signing in itself).</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class AnonymousAllowedAttribute : Attribute;
