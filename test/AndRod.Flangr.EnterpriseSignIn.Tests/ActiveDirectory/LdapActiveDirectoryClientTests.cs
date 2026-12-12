using AndRod.Flangr.EnterpriseSignIn.ActiveDirectory;
using AndRod.Flangr.EnterpriseSignIn.Settings;
using Ardalis.Result;

namespace AndRod.Flangr.EnterpriseSignIn.Tests.ActiveDirectory;

public class LdapActiveDirectoryClientTests
{
    [Theory]
    [InlineData("")]
    public async Task AuthenticateAsync_EmptyPassword_IsUnauthorizedWithoutContactingTheServer(string password)
    {
        // The host is unreachable on purpose: any attempt to connect would give Unavailable, not Unauthorized.
        ActiveDirectorySettings settings = ActiveDirectorySettings.Disabled with { Host = "unreachable.invalid" };
        var client = new LdapActiveDirectoryClient();

        Result<DirectoryUser> result = await client.AuthenticateAsync(
            settings,
            new DirectoryUserName("jdoe", false),
            password,
            TestContext.Current.CancellationToken
        );

        Assert.Equal(ResultStatus.Unauthorized, result.Status);
    }
}
