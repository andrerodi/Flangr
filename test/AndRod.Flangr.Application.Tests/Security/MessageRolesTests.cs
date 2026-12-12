using System.Reflection;
using AndRod.Flangr.Application.Security;
using Mediator;

namespace AndRod.Flangr.Application.Tests.Security;

public class MessageRolesTests
{
    [Fact]
    public void EveryMessage_DeclaresExactlyOneOfRequiresRoleOrAnonymousAllowed()
    {
        string[] offenders =
        [
            .. typeof(CurrentUser)
                .Assembly.GetTypes()
                .Where(t => t is { IsClass: true, IsAbstract: false } && ImplementsMessage(t))
                .Where(t =>
                    (t.GetCustomAttribute<RequiresRoleAttribute>(inherit: false) is null)
                    == (t.GetCustomAttribute<AnonymousAllowedAttribute>(inherit: false) is null)
                )
                .Select(t => t.FullName!)
                .Order(),
        ];

        Assert.True(
            offenders.Length == 0,
            "Messages must declare exactly one of [RequiresRole] or [AnonymousAllowed]: " + string.Join(", ", offenders)
        );
    }

    private static bool ImplementsMessage(Type type) =>
        type.GetInterfaces()
            .Any(i =>
                i.IsGenericType
                && (i.GetGenericTypeDefinition() == typeof(ICommand<>) || i.GetGenericTypeDefinition() == typeof(IQuery<>))
            );
}
