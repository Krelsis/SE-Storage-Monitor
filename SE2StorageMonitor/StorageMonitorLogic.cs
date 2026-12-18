using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SE2StorageMonitor;

internal readonly record struct StorageMetrics(
    double Mass,
    double Capacity,
    int InventoryCount);

internal readonly record struct ItemQuantity(
    string Name,
    double Amount);

internal static class StorageMonitorLogic
{
    private const string ResponsibilityTag = "[StorageResponsibility]";
    private static readonly Regex BracketedTag = new(
        @"\[(?<name>[^]:]+)(?<value>:[^\]]*)?\]",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex StorageItemTag = new(
        @"\[Storage:(.*?)\]",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex ContainerStatusPattern = new(
        @"\(\s*\d+(?:\.\d+)?%\s*\)",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Dictionary<string, string> CanonicalTagNames = BuildCanonicalTagNames();

    public static string UpdateContainerStatus(string name, double percentage)
    {
        var status = $"({Math.Round(percentage).ToString("0", CultureInfo.InvariantCulture)}%)";
        var matches = ContainerStatusPattern.Matches(name);
        if (matches.Count == 0)
            return $"{name.TrimEnd()} {status}";

        var result = new StringBuilder(name);
        for (var index = matches.Count - 1; index > 0; index--)
        {
            var match = matches[index];
            var start = match.Index;
            if (start > 0 && result[start - 1] == ' '
                && (match.Index + match.Length == result.Length || result[match.Index + match.Length] == ' '))
                start--;
            result.Remove(start, match.Index + match.Length - start);
        }

        result.Remove(matches[0].Index, matches[0].Length);
        result.Insert(matches[0].Index, status);
        return result.ToString();
    }

    public static string NormalizeTagCasing(string text) =>
        BracketedTag.Replace(text, match =>
        {
            var tagName = match.Groups["name"].Value;
            if (!CanonicalTagNames.TryGetValue(tagName, out var canonicalName))
                return match.Value;

            var value = match.Groups["value"].Value;
            if (tagName.Equals("Storage", StringComparison.OrdinalIgnoreCase)
                && value.StartsWith(":", StringComparison.Ordinal))
            {
                value = ":" + FormatTitle(value[1..]);
            }

            return $"[{canonicalName}{value}]";
        });

    private static Dictionary<string, string> BuildCanonicalTagNames()
    {
        var knownTags = new[]
        {
            ResponsibilityTag,
            "[StorageIgnore]",
            "[StorageMonitor]",
            "[Storage]",
            "[StorageStatus]",
            "[StorageSummary]",
            "[StorageMass]",
            "[StorageVolume]",
            "[StorageMaxVolume]",
            "[OffWhenTotalStorageFull]",
            "[OffWhenTotalStorageMoreThan]",
            "[OffWhenTotalStorageMoreThanEqualTo]",
            "[OnWhenTotalStorageFull]",
            "[OnWhenTotalStorageMoreThan]",
            "[OnWhenTotalStorageMoreThanEqualTo]"
        };

        return knownTags.ToDictionary(
            tag => tag[1..^1],
            tag => tag[1..^1],
            StringComparer.OrdinalIgnoreCase);
    }

    public static string ResponsibilityOf(string text)
    {
        if (!TryGetResponsibility(text, out var responsibility))
            return "Default";
        return responsibility;
    }

    public static bool TryGetResponsibility(string text, out string responsibility)
    {
        responsibility = "Default";
        var tagIndex = text.IndexOf(ResponsibilityTag, StringComparison.OrdinalIgnoreCase);
        if (tagIndex < 0)
            return false;

        var tagEnd = tagIndex + ResponsibilityTag.Length;
        var valueStart = text.IndexOf('[', tagEnd);
        if (valueStart < 0)
            return false;

        var valueEnd = text.IndexOf(']', valueStart + 1);
        if (valueEnd < 0)
            return false;

        var value = text[(valueStart + 1)..valueEnd].Trim();
        if (value.Length == 0)
            return false;

        responsibility = value;
        return true;
    }

    public static bool HasTag(string text, string tag) =>
        text.Contains(tag, StringComparison.OrdinalIgnoreCase);

    public static bool TryGetStorageItemPattern(string text, out string pattern)
    {
        pattern = string.Empty;
        var match = StorageItemTag.Match(text);
        if (!match.Success)
            return false;

        pattern = match.Groups[1].Value.Trim();
        return pattern.Length > 0;
    }

    public static bool MatchesItemPattern(string itemName, string pattern)
    {
        var normalizedName = itemName.Replace(" ", string.Empty);
        var hasWildcard = pattern.Contains('*') || pattern.Contains('%');
        var escapedWildcard = pattern.IndexOf("\\*", StringComparison.Ordinal) >= 0
            || pattern.IndexOf("\\%", StringComparison.Ordinal) >= 0;

        if (!hasWildcard && !escapedWildcard)
            return normalizedName.Contains(pattern.Replace(" ", string.Empty),
                StringComparison.OrdinalIgnoreCase);

        if (!hasWildcard && escapedWildcard)
        {
            var literal = pattern.Replace("\\*", "*").Replace("\\%", "%");
            return normalizedName.Contains(literal.Replace(" ", string.Empty),
                StringComparison.OrdinalIgnoreCase);
        }

        var regex = WildcardPatternToRegex(pattern);
        return regex.IsMatch(normalizedName);
    }

    public static bool MatchesAnyItemPattern(
        string pattern,
        string firstName,
        string secondName,
        string thirdName,
        string fourthName) =>
        MatchesItemPattern(firstName, pattern)
        || MatchesItemPattern(secondName, pattern)
        || MatchesItemPattern(thirdName, pattern)
        || MatchesItemPattern(fourthName, pattern);

    private static Regex WildcardPatternToRegex(string pattern)
    {
        var expression = new StringBuilder("^");
        for (var index = 0; index < pattern.Length; index++)
        {
            var character = pattern[index];
            if (character == '\\'
                && index + 1 < pattern.Length
                && (pattern[index + 1] == '*' || pattern[index + 1] == '%'))
            {
                expression.Append(Regex.Escape(pattern[index + 1].ToString()));
                index++;
            }
            else if (character == '*' || character == '%')
            {
                expression.Append(".*");
            }
            else
            {
                expression.Append(Regex.Escape(character.ToString()));
            }
        }

        expression.Append('$');
        return new Regex(expression.ToString(), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    public static string FormatTitle(string pattern)
    {
        var value = pattern.Trim();
        value = Regex.Replace(value, @"([a-z0-9])([A-Z])", "$1 $2");
        return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(value.ToLowerInvariant());
    }

    public static string FormatQuantity(double quantity)
    {
        var magnitude = Math.Abs(quantity);
        if (magnitude >= 1_000_000_000_000)
            return $"{(quantity / 1_000_000_000_000).ToString("0.##", CultureInfo.InvariantCulture)}T";
        if (magnitude >= 1_000_000_000)
            return $"{(quantity / 1_000_000_000).ToString("0.##", CultureInfo.InvariantCulture)}B";
        if (magnitude >= 1_000_000)
            return $"{(quantity / 1_000_000).ToString("0.##", CultureInfo.InvariantCulture)}M";
        if (magnitude >= 1_000)
            return $"{(quantity / 1_000).ToString("0.##", CultureInfo.InvariantCulture)}K";

        return quantity.ToString("0.##", CultureInfo.InvariantCulture);
    }

    public static double Percentage(double value, double maximum) =>
        maximum > 0 ? Math.Round(value / maximum * 100, 2) : 0;

    public static StorageMetrics Aggregate(
        IEnumerable<(double Mass, double Capacity)> inventories)
    {
        var mass = 0d;
        var capacity = 0d;
        var count = 0;
        foreach (var inventory in inventories)
        {
            mass += inventory.Mass;
            capacity += inventory.Capacity;
            count++;
        }

        return new StorageMetrics(mass, capacity, count);
    }
}
