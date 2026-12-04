using Jellyfin.Plugin.SourceBadges.Caching;
using Jellyfin.Plugin.SourceBadges.Drawing;
using Jellyfin.Plugin.SourceBadges.Startup;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.SourceBadges;

public class PluginServiceRegistrator : IPluginServiceRegistrator
{
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<BadgeRenderer>();
        serviceCollection.AddSingleton<ImageCacheService>();
        serviceCollection.AddSingleton<IStartupFilter, BadgeStartupFilter>();
    }
}
