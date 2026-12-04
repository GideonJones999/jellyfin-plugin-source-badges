using Jellyfin.Plugin.SourceBadges.Middleware;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;

namespace Jellyfin.Plugin.SourceBadges.Startup;

public class BadgeStartupFilter : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
    {
        return builder =>
        {
            builder.UseMiddleware<BadgeMiddleware>();
            next(builder);
        };
    }
}
