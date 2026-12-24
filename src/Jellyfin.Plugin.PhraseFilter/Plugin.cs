using Jellyfin.Plugin.PhraseFilter.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.PhraseFilter;

/// <summary>Mutes chosen phrases for chosen profiles while they watch.</summary>
public sealed class Plugin : BasePlugin<PluginConfiguration>
{
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
    }

    public static Plugin? Instance { get; private set; }

    public override string Name => "Phrase Filter";

    public override string Description => "Mutes chosen phrases for chosen profiles, without changing media files.";

    public override Guid Id => new("5c0a4b1e-7a53-4d0e-9a53-2f3d5b6f8e21");
}
