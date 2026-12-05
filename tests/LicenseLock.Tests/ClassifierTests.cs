using Xunit;
using LicenseLock.Core;

namespace LicenseLock.Tests;

public class ClassifierTests
{
    [Theory]
    [InlineData("MIT", "Permissive")]
    [InlineData("Apache-2.0", "Permissive")]
    [InlineData("BSD-3-Clause", "Permissive")]
    [InlineData("MIT OR Apache-2.0", "Permissive")]
    [InlineData("LGPL-2.1-only", "WeakCopyleft")]
    [InlineData("MPL-2.0", "WeakCopyleft")]
    [InlineData("ECL-2.0", "Permissive")]
    [InlineData("GPL-3.0-only", "StrongCopyleft")]
    [InlineData("AGPL-3.0-or-later", "StrongCopyleft")]
    [InlineData("AGPL-3.0-or-later OR LicenseRef-commercial", "Commercial")]
    [InlineData("Commercial", "Commercial")]
    [InlineData("LicenseRef-LuckyPenny", "Custom")]
    [InlineData("SomethingMadeUp-1.0", "Unknown")]
    [InlineData("Apache-2.0 WITH LLVM-exception", "Permissive")]
    [InlineData("GPL-2.0-only WITH Classpath-exception-2.0", "StrongCopyleft")]
    [InlineData("Unicode-3.0", "Permissive")]
    [InlineData("Unicode-DFS-2016", "Permissive")]
    [InlineData("BlueOak-1.0.0", "Permissive")]
    [InlineData("X11", "Permissive")]
    [InlineData("Apache-1.1", "Permissive")]
    public void Categorizes_Spdx_Expressions(string expression, string expectedName)
    {
        var expected = Enum.Parse<LicenseCategory>(expectedName);
        var category = LicenseClassifier.Categorize(new LicenseInfo(LicenseKind.Spdx, expression));
        Assert.Equal(expected, category);
    }

    [Fact]
    public void No_License_Is_Unknown()
    {
        Assert.Equal(LicenseCategory.Unknown, LicenseClassifier.Categorize(LicenseInfo.Unknown));
    }

    [Fact]
    public void Embedded_File_Is_Custom()
    {
        Assert.Equal(LicenseCategory.Custom,
            LicenseClassifier.Categorize(new LicenseInfo(LicenseKind.File, "LICENSE.txt")));
    }

    [Fact]
    public void Commercial_Url_Is_Commercial()
    {
        var info = new LicenseInfo(LicenseKind.Url, "https://luckypennysoftware.com/commercial-license");
        Assert.Equal(LicenseCategory.Commercial, LicenseClassifier.Categorize(info));
    }

    [Fact]
    public void LGPL_Is_Not_Swallowed_By_GPL_Prefix()
    {
        Assert.Equal(LicenseCategory.WeakCopyleft,
            LicenseClassifier.CategorizeExpression("LGPL-3.0-only"));
    }
}
