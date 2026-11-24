using TndZip.Core.Launch;

namespace TndZip.Core.Tests;

public class LaunchArgsTests
{
    [Theory]
    [InlineData(new string[0], LaunchVerb.Create, new string[0])]
    [InlineData(new[] { "create", "a", "b" }, LaunchVerb.Create, new[] { "a", "b" })]
    [InlineData(new[] { "a", "b" }, LaunchVerb.Create, new[] { "a", "b" })]
    [InlineData(new[] { "EXTRACT", "x.zip" }, LaunchVerb.Extract, new[] { "x.zip" })]
    [InlineData(new[] { "extract-to", "x.zip" }, LaunchVerb.ExtractTo, new[] { "x.zip" })]
    public void Parse_Cases(string[] args, LaunchVerb verb, string[] paths)
    {
        var r = LaunchArgs.Parse(args);
        Assert.Equal(verb, r.Verb);
        Assert.Equal(paths, r.Paths);
    }

    [Theory]
    [InlineData("extract")]
    [InlineData("extract-to")]
    public void Parse_ExtractWithoutOnePath_Throws(string verb)
    {
        var e = Assert.Throws<UserFacingException>(() => LaunchArgs.Parse([verb]));
        Assert.Equal("展開する書庫を 1 つ指定してください。", e.Message);
        Assert.Throws<UserFacingException>(() => LaunchArgs.Parse([verb, "a.zip", "b.zip"]));
    }
}
