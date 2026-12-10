using System.Reflection;
using AndRod.Flangr.Application.Security;
using Ardalis.Result;
using Mediator;

namespace AndRod.Flangr.Application.Behaviors;

/// <summary>
/// Lets a message through only if the current user may send it: no user gives
/// <see cref="ResultStatus.Unauthorized"/>, a role below the one the message requires gives
/// <see cref="ResultStatus.Forbidden"/>. A message with neither <see cref="RequiresRoleAttribute"/> nor
/// <see cref="AnonymousAllowedAttribute"/> is refused (fail closed).
/// </summary>
/// <remarks>Messages whose response is not an Ardalis <see cref="Result"/> or <see cref="Result{T}"/> get an <see cref="UnauthorizedAccessException"/> instead.</remarks>
internal sealed class AuthorizationBehavior<TMessage, TResponse>(ICurrentUser currentUser)
    : IPipelineBehavior<TMessage, TResponse>
    where TMessage : notnull, IMessage
{
    private static readonly bool Anonymous = typeof(TMessage).GetCustomAttribute<AnonymousAllowedAttribute>(false) is not null;
    private static readonly RequiresRoleAttribute? Requirement = typeof(TMessage).GetCustomAttribute<RequiresRoleAttribute>(false);

    public ValueTask<TResponse> Handle(
        TMessage message,
        MessageHandlerDelegate<TMessage, TResponse> next,
        CancellationToken cancellationToken
    )
    {
        if (Anonymous && Requirement is null)
        {
            return next(message, cancellationToken);
        }

        CurrentUser? user = currentUser.User;

        if (Requirement is null)
        {
            return Deny(Results.Forbidden, $"{typeof(TMessage).Name} declares no required role.");
        }

        if (user is null)
        {
            return Deny(Results.Unauthorized, "Not signed in.");
        }

        return user.IsAtLeast(Requirement.Minimum)
            ? next(message, cancellationToken)
            : Deny(Results.Forbidden, $"{typeof(TMessage).Name} requires the {Requirement.Minimum} role.");
    }

    private static ValueTask<TResponse> Deny(Func<TResponse>? create, string reason) =>
        create is not null ? new(create()) : throw new UnauthorizedAccessException(reason);

    /// <summary>Builds <c>Result.Unauthorized()</c> / <c>Result.Forbidden()</c> or the <c>Result&lt;T&gt;</c> form for <typeparamref name="TResponse"/>.</summary>
    private static class Results
    {
        public static readonly Func<TResponse>? Unauthorized = Build(nameof(Result.Unauthorized), () => Result.Unauthorized());
        public static readonly Func<TResponse>? Forbidden = Build(nameof(Result.Forbidden), () => Result.Forbidden());

        private static Func<TResponse>? Build(string name, Func<Result> plain)
        {
            Type type = typeof(TResponse);

            if (type == typeof(Result))
            {
                return () => (TResponse)(object)plain();
            }

            if (!type.IsGenericType || type.GetGenericTypeDefinition() != typeof(Result<>))
            {
                return null;
            }

            MethodInfo method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Single(m => m.Name == name && m.GetParameters().Length == 0);

            return method.CreateDelegate<Func<TResponse>>();
        }
    }
}
