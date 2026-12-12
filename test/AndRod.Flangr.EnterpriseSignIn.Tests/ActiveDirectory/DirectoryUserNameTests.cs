using AndRod.Flangr.EnterpriseSignIn.ActiveDirectory;
using Ardalis.Result;

namespace AndRod.Flangr.EnterpriseSignIn.Tests.ActiveDirectory;

public class DirectoryUserNameTests
{
    [Theory]
    [InlineData("jdoe", "jdoe", false)]
    [InlineData("CORP\\jdoe", "jdoe", false)]
    [InlineData("jdoe@corp.local", "jdoe@corp.local", true)]
    public void Parse_AcceptsTheThreeForms(string typed, string name, bool isUpn)
    {
        Result<DirectoryUserName> result = DirectoryUserName.Parse(typed);

        Assert.True(result.IsSuccess);
        Assert.Equal(new DirectoryUserName(name, isUpn), result.Value);
    }

    [Theory]
    [InlineData("*")]
    [InlineData("CORP\\*")]
    public void Parse_RejectsWildcardOnly(string typed) =>
        Assert.Equal(ResultStatus.Invalid, DirectoryUserName.Parse(typed).Status);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("CORP\\")]
    [InlineData("CORP\\  ")]
    public void Parse_RejectsEmptyAfterBackslash(string typed) =>
        Assert.Equal(ResultStatus.Invalid, DirectoryUserName.Parse(typed).Status);
}
