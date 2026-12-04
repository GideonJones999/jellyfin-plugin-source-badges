using MediaBrowser.Controller.Entities;
using SkiaSharp;

namespace Jellyfin.Plugin.SourceBadges.Rules;

public enum MatchKind
{
    Tag,
    Path
}

public sealed record BadgeRule(string RawLine, MatchKind Kind, string Value, SKColor[] Colors, string? LogoPath)
{
    public bool Matches(BaseItem item)
    {
        return Kind switch
        {
            MatchKind.Tag => item.Tags is not null
                && item.Tags.Any(t => string.Equals(t, Value, StringComparison.OrdinalIgnoreCase)),
            MatchKind.Path => !string.IsNullOrEmpty(item.Path)
                && item.Path.Contains(Value, StringComparison.OrdinalIgnoreCase),
            _ => false
        };
    }

    /// <summary>Parses the rules text. Bad lines are skipped and reported through <paramref name="errors"/>.</summary>
    public static IReadOnlyList<BadgeRule> ParseAll(string? text, List<string>? errors = null)
    {
        var rules = new List<BadgeRule>();
        if (string.IsNullOrWhiteSpace(text))
        {
            return rules;
        }

        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal))
            {
                continue;
            }

            var parts = line.Split('|').Select(p => p.Trim()).ToArray();
            if (parts.Length < 2)
            {
                errors?.Add($"Needs at least 'match | color': {line}");
                continue;
            }

            var match = parts[0];
            var colon = match.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0 || colon == match.Length - 1)
            {
                errors?.Add($"Match must look like tag:Name or path:text: {line}");
                continue;
            }

            var kindText = match[..colon].Trim().ToLowerInvariant();
            var value = match[(colon + 1)..].Trim();
            MatchKind kind;
            if (kindText == "tag")
            {
                kind = MatchKind.Tag;
            }
            else if (kindText == "path")
            {
                kind = MatchKind.Path;
            }
            else
            {
                errors?.Add($"Unknown match type '{kindText}' (use tag: or path:): {line}");
                continue;
            }

            // One color, or two separated by a comma for a gradient (corner -> outer edge).
            var colorTexts = parts[1].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var colors = new List<SKColor>();
            foreach (var ct in colorTexts.Take(2))
            {
                if (SKColor.TryParse(ct, out var c))
                {
                    colors.Add(c);
                }
            }

            if (colors.Count == 0 || colors.Count != Math.Min(colorTexts.Length, 2))
            {
                errors?.Add($"Can't read color '{parts[1]}': {line}");
                continue;
            }

            var logo = parts.Length >= 3 && parts[2].Length > 0 ? parts[2] : null;
            rules.Add(new BadgeRule(line, kind, value, colors.ToArray(), logo));
        }

        return rules;
    }
}
