using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.PhraseFilter.Configuration;

public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>Gets or sets the profiles the filter applies to. Everyone else is untouched.</summary>
    public Guid[] FilteredUserIds { get; set; } = [];

    /// <summary>Gets or sets a value indicating whether every spelling of "God damn" is muted.</summary>
    public bool MuteGodDamn { get; set; } = true;

    /// <summary>Gets or sets other words or phrases to mute.</summary>
    public string[] ExtraPhrases { get; set; } = [];

    /// <summary>Gets or sets the extra silence, in milliseconds, before and after a muted subtitle entry.</summary>
    public int PaddingMs { get; set; } = 150;

    /// <summary>Gets or sets where the speech model is. Empty means ggml-small.en.bin in the plugin's data folder.</summary>
    public string SpeechModelPath { get; set; } = string.Empty;
}
