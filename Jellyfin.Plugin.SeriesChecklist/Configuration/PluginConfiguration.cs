using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.SeriesChecklist.Configuration;

public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>Gets or sets an optional TMDb v3 API key. Empty uses the key built into Jellyfin's TMDb provider.</summary>
    public string TmdbApiKey { get; set; } = string.Empty;

    /// <summary>Gets or sets the item tag that marks a digital-only copy (shown as "Digital", still counted as missing on disc).</summary>
    public string DigitalTag { get; set; } = "Apple TV";

    /// <summary>Gets or sets a value indicating whether the series row is added to movie pages.</summary>
    public bool ShowOnMoviePages { get; set; } = true;

    /// <summary>Gets or sets the TMDb metadata language.</summary>
    public string Language { get; set; } = "en-US";
}
