using System.Security.Claims;
using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.Security;

namespace AndRod.Flangr.Application.Tests.Security;

public class SessionClaimsTests
{
    public static TheoryData<SignInMethod> Methods =>
        [SignInMethod.Local, SignInMethod.From("ActiveDirectory"), SignInMethod.From("OpenIdConnect")];

    [Theory]
    [MemberData(nameof(Methods))]
    public void ToPrincipal_ThenToCurrentUser_RoundTrips(SignInMethod method)
    {
        AuthenticatedUser user = new("u1", "ann", "Ann A.", method, Role.Engineer, "stamp");

        ClaimsPrincipal principal = SessionClaims.ToPrincipal(user, "sid", DateTimeOffset.UnixEpoch, "Cookies");

        Assert.True(principal.Identity!.IsAuthenticated);
        Assert.Equal(new CurrentUser("u1", "ann", "Ann A.", method, Role.Engineer), SessionClaims.ToCurrentUser(principal));
    }

    [Fact]
    public void ToCurrentUser_Anonymous_IsNull() =>
        Assert.Null(SessionClaims.ToCurrentUser(new ClaimsPrincipal(new ClaimsIdentity())));

    [Fact]
    public void ToCurrentUser_UnknownRoleName_IsNull()
    {
        ClaimsIdentity identity = new(
            [
                new Claim(ClaimTypes.NameIdentifier, "u1"),
                new Claim(ClaimTypes.Name, "ann"),
                new Claim(SessionClaims.DISPLAY_NAME, "Ann"),
                new Claim(SessionClaims.METHOD, nameof(SignInMethod.Local)),
                new Claim(ClaimTypes.Role, "Overlord"),
            ],
            "Cookies"
        );

        Assert.Null(SessionClaims.ToCurrentUser(new ClaimsPrincipal(identity)));
    }

    private static ClaimsPrincipal WithClaims(string method, string role) =>
        new(
            new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.NameIdentifier, "u1"),
                    new Claim(ClaimTypes.Name, "ann"),
                    new Claim(SessionClaims.DISPLAY_NAME, "Ann"),
                    new Claim(SessionClaims.METHOD, method),
                    new Claim(ClaimTypes.Role, role),
                ],
                "Cookies"
            )
        );

    [Fact]
    public void ToCurrentUser_ValidNames_Works() =>
        Assert.NotNull(SessionClaims.ToCurrentUser(WithClaims("Local", "Viewer")));

    [Theory]
    [InlineData("2")]
    [InlineData("99")]
    [InlineData("-1")]
    public void ToCurrentUser_NumericRole_IsNull(string role) =>
        Assert.Null(SessionClaims.ToCurrentUser(WithClaims("Local", role)));

    [Theory]
    [InlineData("0")]
    [InlineData("99")]
    [InlineData("3")]
    public void ToCurrentUser_NumericMethod_IsNull(string method) =>
        Assert.Null(SessionClaims.ToCurrentUser(WithClaims(method, "Viewer")));

    [Fact]
    public void ToCurrentUser_SystemMethod_IsNull() =>
        Assert.Null(SessionClaims.ToCurrentUser(WithClaims("System", "Admin")));

    [Theory]
    [InlineData("Local")]
    [InlineData("ActiveDirectory")]
    [InlineData("OpenIdConnect")]
    public void ToCurrentUser_ExistingMethodClaims_StillParse(string claim)
    {
        CurrentUser? user = SessionClaims.ToCurrentUser(WithClaims(claim, "Viewer"));

        Assert.NotNull(user);
        // The Enterprise sign-in plugin signs in with the same method names the core used, so existing cookies stay valid.
        Assert.Equal(SignInMethod.From(claim), user.Method);
    }

    [Fact]
    public void ToCurrentUser_PluginMethodClaim_Parses() =>
        Assert.Equal(SignInMethod.From("TestPlugin"), SessionClaims.ToCurrentUser(WithClaims("TestPlugin", "Viewer"))?.Method);

    [Theory]
    [InlineData("")]
    [InlineData("Bad Name")]
    [InlineData("2")]
    [InlineData("Lökal")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")] // 41 letters
    public void ToCurrentUser_InvalidMethodClaim_IsNull(string method) =>
        Assert.Null(SessionClaims.ToCurrentUser(WithClaims(method, "Viewer")));

    [Fact]
    public void SignInMethod_FortyLetters_IsValid() =>
        Assert.True(SignInMethod.TryFrom(new string('A', 40), out _));

    [Fact]
    public void NewSessionId_IsUniqueBase64Url()
    {
        string a = SessionClaims.NewSessionId();

        Assert.NotEqual(a, SessionClaims.NewSessionId());
        Assert.Equal(22, a.Length);
        Assert.DoesNotContain(a, c => c is '+' or '/' or '=');
    }
}
