using Jellyfin.Plugin.PhraseFilter.Playback;
using MediaBrowser.Controller;
using MediaBrowser.Controller.MediaEncoding;
using MediaBrowser.Controller.Plugins;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.PhraseFilter;

/// <summary>Connects the plugin to Jellyfin when the server starts.</summary>
public sealed class PluginServiceRegistrator : IPluginServiceRegistrator
{
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<PhraseScanner>();
        serviceCollection.Configure<MvcOptions>(options => options.Filters.Add<PlaybackInfoFilter>());

        // Wrap Jellyfin's transcode manager. If a future version registers it differently, refuse to load rather than not mute.
        var original = serviceCollection.LastOrDefault(d => d.ServiceType == typeof(ITranscodeManager));
        var originalType = original?.ImplementationType
            ?? throw new InvalidOperationException("Phrase Filter does not support this version of Jellyfin.");
        serviceCollection.Remove(original);
        serviceCollection.AddSingleton<ITranscodeManager>(services => ActivatorUtilities.CreateInstance<MutingTranscodeManager>(
            services,
            (ITranscodeManager)ActivatorUtilities.CreateInstance(services, originalType)));
    }
}
