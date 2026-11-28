using Xunit;
using LicenseLock.Core;

namespace LicenseLock.Tests;

public class ClassifierTests
{
    [Theory]
    [InlineData("MIT", LicenseCategory.Permissive)]
    [InlineData("Apache-2.0", LicenseCategory.Permissive)]
    [InlineData("BSD-3-Clause", LicenseCategory.Permissive)]
    [InlineData("MIT OR Apache-2.0", LicenseCategory.Permissive)]
    [InlineData("LGPL-2.1-only", LicenseCategory.WeakCopyleft)]
    [InlineData("MPL-2.0", LicenseCategory.WeakCopyleft)]
    [InlineData("ECL-2.0", LicenseCategory.Permissive)]
    [InlineData("GPL-3.0-only", LicenseCategory.StrongCopyleft)]
    [InlineData("AGPL-3.0-or-later", LicenseCategory.StrongCopyleft)]
    [InlineData("AGPL-3.0-or-later OR LicenseRef-commercial", LicenseCategory.Commercial)]
    [InlineData("Commercial", LicenseCategory.Commercial)]
    [InlineData("LicenseRef-LuckyPenny", LicenseCategory.Custom)]
    [InlineData("SomethingMadeUp-1.0", LicenseCategory.Unknown)]
    public void Categorizes_Spdx_Expressions(string expression, LicenseCategory expected)
    {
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
