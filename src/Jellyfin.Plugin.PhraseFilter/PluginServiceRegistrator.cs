using Jellyfin.Plugin.PhraseFilter.Playback;
using Jellyfin.Plugin.PhraseFilter.Speech;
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
        // Checked first: Jellyfin keeps whatever was registered before a failure, which would leave the plugin half working.
        var original = serviceCollection.LastOrDefault(d => d.ServiceType == typeof(ITranscodeManager));
        var originalType = original?.ImplementationType
            ?? throw new InvalidOperationException("Phrase Filter does not support this version of Jellyfin.");

        serviceCollection.AddSingleton<PhraseScanner>();
        serviceCollection.AddSingleton<MovieAudio>();
        serviceCollection.AddSingleton<PhraseTimingStore>();
        serviceCollection.Configure<MvcOptions>(options => options.Filters.Add<PlaybackInfoFilter>());

        // Wrap Jellyfin's own transcode manager.
        serviceCollection.Remove(original!);
        serviceCollection.AddSingleton<ITranscodeManager>(services => ActivatorUtilities.CreateInstance<MutingTranscodeManager>(
            services,
            (ITranscodeManager)ActivatorUtilities.CreateInstance(services, originalType)));
    }
}
