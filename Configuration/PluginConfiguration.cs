using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.SourceBadges.Configuration;

public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// One rule per line: <c>match | #color | /path/to/logo.png</c>.
    /// match is <c>tag:Name</c> or <c>path:text</c> (case-insensitive substring of the item's file path).
    /// The logo is optional: the name of a logo uploaded on the settings page, or a full path to a PNG. Lines starting with // are ignored. First matching rule wins.
    /// </summary>
    public string Rules { get; set; } = "path:.strm | #9622D2,#37BCF8";

    /// <summary>TopLeft, TopRight, BottomLeft or BottomRight.</summary>
    public string Position { get; set; } = "TopLeft";

    /// <summary>Badge radius as a fraction of the image's shorter edge.</summary>
    public double BadgeSize { get; set; } = 0.18;

    /// <summary>Opacity of the thin dark rim around the badge (helps on bright posters). 0 disables.</summary>
    public double RimOpacity { get; set; } = 0.35;

    public bool ProcessPrimary { get; set; } = true;

    public bool ProcessThumb { get; set; }

    public bool ProcessBackdrop { get; set; }

    public int CacheExpirationHours { get; set; } = 0;
}
