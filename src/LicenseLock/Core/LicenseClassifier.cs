namespace LicenseLock.Core;

/// <summary>Classifies declared licenses into risk categories.</summary>
internal static class LicenseClassifier
{
    private static readonly HashSet<string> Permissive = new(StringComparer.OrdinalIgnoreCase)
    {
        "MIT", "MIT-0", "Apache-2.0", "BSD-1-Clause", "BSD-2-Clause", "BSD-3-Clause",
        "0BSD", "ISC", "MS-PL", "Unlicense", "CC0-1.0", "Zlib", "BSL-1.0", "WTFPL",
        "PostgreSQL", "UPL-1.0", "ECL-2.0", "Artistic-2.0", "Python-2.0", "CC-BY-4.0", "NCSA",
        "BlueOak-1.0.0", "Unicode-3.0", "Unicode-DFS-2016", "X11", "Apache-1.1"
    };

    private static readonly string[] WeakCopyleftPrefixes =
        ["LGPL", "MPL-", "EPL-", "EUPL", "CDDL", "CPL-", "MS-RL", "CPAL"];

    private static readonly string[] StrongCopyleftPrefixes =
        ["AGPL", "GPL", "SSPL", "CC-BY-SA", "OSL-"];

    private static readonly string[] CommercialMarkers =
        ["commercial", "lucky penny", "proprietary", "xceed"];

    public static LicenseCategory Categorize(LicenseInfo license)
    {
        switch (license.Kind)
        {
            case LicenseKind.Unknown:
                return LicenseCategory.Unknown;

            case LicenseKind.File:
                return LicenseCategory.Custom;

            case LicenseKind.Url:
                return ContainsCommercialMarker(license.Value)
                    ? LicenseCategory.Commercial
                    : LicenseCategory.Custom;

            case LicenseKind.Spdx:
                return CategorizeExpression(license.Value);

            default:
                return LicenseCategory.Unknown;
        }
    }

    /// <summary>
    /// Categorizes an SPDX expression. Compound expressions get the worst
    /// category of their operands: "MIT OR Apache-2.0" is permissive,
    /// "MIT AND AGPL-3.0-only" is strong copyleft.
    /// </summary>
    public static LicenseCategory CategorizeExpression(string expression)
    {
        var worst = LicenseCategory.Permissive;
        var sawOperand = false;

        foreach (var raw in SplitOperands(expression))
        {
            var operand = raw.Trim().Trim('(', ')')
                .Replace("-only", "", StringComparison.OrdinalIgnoreCase)
                .Replace("-or-later", "", StringComparison.OrdinalIgnoreCase)
                .Trim();
            if (operand.Length == 0)
                continue;

            sawOperand = true;
            var category = CategorizeOperand(operand);
            if (Rank(category) > Rank(worst))
                worst = category;
        }

        return sawOperand ? worst : LicenseCategory.Unknown;
    }

    private static LicenseCategory CategorizeOperand(string operand)
    {
        // "Apache-2.0 WITH LLVM-exception": an exception only adds permissions,
        // so the base license decides the category.
        var withIndex = operand.IndexOf(" WITH ", StringComparison.OrdinalIgnoreCase);
        if (withIndex > 0)
            operand = operand[..withIndex].Trim();

        if (ContainsCommercialMarker(operand))
            return LicenseCategory.Commercial;
        if (Permissive.Contains(operand))
            return LicenseCategory.Permissive;

        // LGPL is checked before GPL so it is not swallowed by the GPL prefix.
        foreach (var prefix in WeakCopyleftPrefixes)
            if (operand.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return LicenseCategory.WeakCopyleft;
        foreach (var prefix in StrongCopyleftPrefixes)
            if (operand.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return LicenseCategory.StrongCopyleft;

        if (operand.StartsWith("LicenseRef", StringComparison.OrdinalIgnoreCase))
            return LicenseCategory.Custom;

        return LicenseCategory.Unknown;
    }

    private static readonly string[] OperandSeparators = [" OR ", " AND ", " or ", " and "];

    private static string[] SplitOperands(string expression)
    {
        var withoutParens = expression.Replace("(", " ", StringComparison.Ordinal).Replace(")", " ", StringComparison.Ordinal);
        return withoutParens.Split(OperandSeparators, StringSplitOptions.RemoveEmptyEntries);
    }

    private static bool ContainsCommercialMarker(string value)
    {
        foreach (var marker in CommercialMarkers)
            if (value.Contains(marker, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    private static int Rank(LicenseCategory category) => category switch
    {
        LicenseCategory.Permissive => 0,
        LicenseCategory.WeakCopyleft => 1,
        LicenseCategory.StrongCopyleft => 2,
        LicenseCategory.Custom => 3,
        LicenseCategory.Commercial => 4,
        LicenseCategory.Unknown => 5,
        _ => 5
    };
}
