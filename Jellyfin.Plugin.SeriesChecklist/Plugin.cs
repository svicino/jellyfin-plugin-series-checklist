using Jellyfin.Plugin.SeriesChecklist.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.SeriesChecklist;

/// <summary>
/// Shows every movie in a film series on its detail page, marking which ones are in the library.
/// </summary>
public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
    }

    public static Plugin? Instance { get; private set; }

    public override string Name => "Series Checklist";

    public override Guid Id => Guid.Parse("00dfb1f9-2300-43cd-8844-eb396f1d1b7b");

    public override string Description => "Shows the other movies in a film series on each movie page, in order, and which ones you own.";

    public IEnumerable<PluginPageInfo> GetPages()
    {
        yield return new PluginPageInfo
        {
            Name = "SeriesChecklist",
            DisplayName = "Series Checklist",
            EmbeddedResourcePath = GetType().Namespace + ".Configuration.configPage.html",
            EnableInMainMenu = true,
            MenuIcon = "playlist_add_check"
        };
    }
}
