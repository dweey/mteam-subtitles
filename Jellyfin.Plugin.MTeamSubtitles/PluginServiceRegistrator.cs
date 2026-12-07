using Jellyfin.Plugin.MTeamSubtitles.Api;
using Jellyfin.Plugin.MTeamSubtitles.Providers;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using MediaBrowser.Controller.Subtitles;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.MTeamSubtitles;

/// <summary>
/// Registers plugin services with Jellyfin's dependency injection container.
/// </summary>
public sealed class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddHttpClient(MTeamApiClient.HttpClientName);
        serviceCollection.AddSingleton<IMTeamApiClient, MTeamApiClient>();
        serviceCollection.AddSingleton<ISubtitleProvider, MTeamSubtitleProvider>();
    }
}
