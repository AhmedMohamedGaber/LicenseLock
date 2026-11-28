using Xunit;
using LicenseLock.Core;

namespace LicenseLock.Tests;

public class SemanticVersionTests
{
    [Theory]
    [InlineData("1.0.0", "1.0.1", -1)]
    [InlineData("1.0.1", "1.0.0", 1)]
    [InlineData("2.0.0", "10.0.0", -1)]
    [InlineData("1.0.0-alpha", "1.0.0", -1)]
    [InlineData("1.0.0-alpha", "1.0.0-alpha.1", -1)]
    [InlineData("1.0.0-alpha.1", "1.0.0-alpha.2", -1)]
    [InlineData("1.0.0-beta.2", "1.0.0-beta.11", -1)]
    [InlineData("13.0.0", "13.0.0", 0)]
    [InlineData("1.2.3+build.5", "1.2.3", 0)]
    public void Ordering_Matches_SemVer(string a, string b, int expectedSign)
    {
        Assert.True(SemanticVersion.TryParse(a, out var va));
        Assert.True(SemanticVersion.TryParse(b, out var vb));
        Assert.Equal(expectedSign, Math.Sign(va.CompareTo(vb)));
    }

    [Theory]
    [InlineData("not-a-version")]
    [InlineData("")]
    [InlineData(null)]
    public void Rejects_Garbage(string? text)
    {
        Assert.False(SemanticVersion.TryParse(text, out _));
    }
}
