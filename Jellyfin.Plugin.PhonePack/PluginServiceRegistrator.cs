using Jellyfin.Plugin.PhonePack.Services;
using Jellyfin.Plugin.PhonePack.Tasks;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.PhonePack;

/// <summary>
/// Registers the plugin's services and scheduled tasks with Jellyfin.
/// </summary>
public class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<PackManifestStore>();
        serviceCollection.AddSingleton<PhonePackService>();
        serviceCollection.AddSingleton<IScheduledTask, PackForTonightTask>();
        serviceCollection.AddSingleton<IScheduledTask, CleanupWatchedPacksTask>();
    }
}
