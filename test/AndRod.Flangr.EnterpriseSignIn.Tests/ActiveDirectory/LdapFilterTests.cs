using AndRod.Flangr.EnterpriseSignIn.ActiveDirectory;

namespace AndRod.Flangr.EnterpriseSignIn.Tests.ActiveDirectory;

public class LdapFilterTests
{
    [Theory]
    [InlineData("*)(uid=*", "\\2a\\29\\28uid=\\2a")]
    [InlineData("a\\b", "a\\5cb")]
    [InlineData("a\0b", "a\\00b")]
    [InlineData("plain", "plain")]
    public void Escape_EscapesRfc4515Characters(string value, string expected) =>
        Assert.Equal(expected, LdapFilter.Escape(value));
}
