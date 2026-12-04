using System.Text.RegularExpressions;
using Jellyfin.Plugin.SourceBadges.Caching;
using Jellyfin.Plugin.SourceBadges.Configuration;
using Jellyfin.Plugin.SourceBadges.Drawing;
using Jellyfin.Plugin.SourceBadges.Rules;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Net.Http.Headers;

namespace Jellyfin.Plugin.SourceBadges.Middleware;

/// <summary>
/// Intercepts item image requests. If the item matches a badge rule, the image the server would
/// have sent is captured, the badge is drawn on it, and the result is sent (and cached) instead.
/// Everything else passes straight through untouched.
/// </summary>
public partial class BadgeMiddleware
{
    private const long MaxImageBytes = 25 * 1024 * 1024;

    private static readonly object RulesLock = new();
    private static string? _rulesText;
    private static IReadOnlyList<BadgeRule> _rules = Array.Empty<BadgeRule>();

    private readonly RequestDelegate _next;
    private readonly ILibraryManager _libraryManager;
    private readonly BadgeRenderer _renderer;
    private readonly ImageCacheService _cache;
    private readonly ILogger<BadgeMiddleware> _logger;

    public BadgeMiddleware(
        RequestDelegate next,
        ILibraryManager libraryManager,
        BadgeRenderer renderer,
        ImageCacheService cache,
        ILogger<BadgeMiddleware> logger)
    {
        _next = next;
        _libraryManager = libraryManager;
        _renderer = renderer;
        _cache = cache;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (!TryParseRequest(context, out var itemId, out var imageType, out var imageIndex))
        {
            await _next(context).ConfigureAwait(false);
            return;
        }

        var config = Plugin.Instance?.Configuration;
        if (config is null || !ShouldProcess(config, imageType))
        {
            await _next(context).ConfigureAwait(false);
            return;
        }

        BadgeRule? rule = null;
        long dateModified = 0;
        try
        {
            var item = _libraryManager.GetItemById(itemId);
            if (item is not null)
            {
                rule = GetRules(config).FirstOrDefault(r => r.Matches(item));
                dateModified = item.DateModified.ToUniversalTime().Ticks;
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Source Badges: could not look up item {ItemId}", itemId);
        }

        if (rule is null)
        {
            await _next(context).ConfigureAwait(false);
            return;
        }

        var cacheKey = ImageCacheService.BuildKey(
            "v1",
            itemId.ToString("N"),
            imageType,
            imageIndex ?? "0",
            context.Request.QueryString.Value,
            context.Request.Headers.Accept.ToString().Contains("image/webp", StringComparison.OrdinalIgnoreCase),
            dateModified,
            rule.RawLine,
            BadgeRenderer.GetLogoVersion(rule.LogoPath),
            config.Position,
            config.BadgeSize,
            config.RimOpacity);

        var etag = $"\"sb-{cacheKey[..32]}\"";
        if (context.Request.Headers.IfNoneMatch.ToString().Contains(etag, StringComparison.Ordinal))
        {
            context.Response.StatusCode = StatusCodes.Status304NotModified;
            SetCacheHeaders(context, etag);
            return;
        }

        var cached = _cache.Get(cacheKey, config.CacheExpirationHours);
        if (cached is not null)
        {
            await WriteImageAsync(context, cached.Value.Bytes, cached.Value.ContentType, etag).ConfigureAwait(false);
            return;
        }

        // Make sure the server sends us a full image body rather than a 304 or a byte range.
        context.Request.Headers.Remove(HeaderNames.IfNoneMatch);
        context.Request.Headers.Remove(HeaderNames.IfModifiedSince);
        context.Request.Headers.Remove(HeaderNames.IfRange);
        context.Request.Headers.Remove(HeaderNames.Range);

        var originalBody = context.Response.Body;
        await using var buffer = new MemoryStream();
        context.Response.Body = buffer;
        try
        {
            await _next(context).ConfigureAwait(false);
        }
        finally
        {
            context.Response.Body = originalBody;
        }

        var contentType = context.Response.ContentType ?? string.Empty;
        if (context.Response.StatusCode != StatusCodes.Status200OK
            || !contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
            || buffer.Length == 0
            || buffer.Length > MaxImageBytes)
        {
            await FlushOriginalAsync(context, buffer, originalBody).ConfigureAwait(false);
            return;
        }

        byte[]? processed = null;
        try
        {
            processed = _renderer.Render(buffer.ToArray(), contentType, rule, config);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Source Badges: drawing failed for {ItemId}", itemId);
        }

        if (processed is null)
        {
            await FlushOriginalAsync(context, buffer, originalBody).ConfigureAwait(false);
            return;
        }

        _cache.Set(cacheKey, processed, contentType);
        context.Response.ContentType = contentType;
        context.Response.ContentLength = processed.Length;
        SetCacheHeaders(context, etag);
        await originalBody.WriteAsync(processed).ConfigureAwait(false);
    }

    internal static IReadOnlyList<BadgeRule> GetRules(PluginConfiguration config)
    {
        lock (RulesLock)
        {
            if (!string.Equals(_rulesText, config.Rules, StringComparison.Ordinal))
            {
                _rules = BadgeRule.ParseAll(config.Rules);
                _rulesText = config.Rules;
            }

            return _rules;
        }
    }

    private static async Task FlushOriginalAsync(HttpContext context, MemoryStream buffer, Stream originalBody)
    {
        buffer.Position = 0;
        if (buffer.Length > 0)
        {
            context.Response.ContentLength = buffer.Length;
            await buffer.CopyToAsync(originalBody).ConfigureAwait(false);
        }
    }

    private static async Task WriteImageAsync(HttpContext context, byte[] bytes, string contentType, string etag)
    {
        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.ContentType = contentType;
        context.Response.ContentLength = bytes.Length;
        SetCacheHeaders(context, etag);
        await context.Response.Body.WriteAsync(bytes).ConfigureAwait(false);
    }

    private static void SetCacheHeaders(HttpContext context, string etag)
    {
        // Revalidate rather than cache for a year, so rule or logo changes show up on clients.
        context.Response.Headers.ETag = etag;
        context.Response.Headers.CacheControl = "no-cache";
        context.Response.Headers.Remove(HeaderNames.LastModified);
        context.Response.Headers.Remove(HeaderNames.Expires);
    }

    private static bool ShouldProcess(PluginConfiguration config, string imageType)
    {
        return imageType.ToLowerInvariant() switch
        {
            "primary" => config.ProcessPrimary,
            "thumb" => config.ProcessThumb,
            "backdrop" => config.ProcessBackdrop,
            _ => false
        };
    }

    private static bool TryParseRequest(HttpContext context, out Guid itemId, out string imageType, out string? imageIndex)
    {
        itemId = Guid.Empty;
        imageType = string.Empty;
        imageIndex = null;

        if (!HttpMethods.IsGet(context.Request.Method))
        {
            return false;
        }

        var path = context.Request.Path.Value;
        if (string.IsNullOrEmpty(path))
        {
            return false;
        }

        var match = ImageRequestRegex().Match(path);
        if (!match.Success || !Guid.TryParse(match.Groups["id"].Value, out itemId))
        {
            return false;
        }

        imageType = match.Groups["type"].Value;
        imageIndex = match.Groups["index"].Success ? match.Groups["index"].Value : null;
        return true;
    }

    // Not anchored to the start, so it also works when the server has a base URL like /jellyfin.
    [GeneratedRegex(@"/Items/(?<id>[0-9a-fA-F]{8}-?[0-9a-fA-F]{4}-?[0-9a-fA-F]{4}-?[0-9a-fA-F]{4}-?[0-9a-fA-F]{12})/Images/(?<type>[A-Za-z]+)(?:/(?<index>\d+))?/?$", RegexOptions.IgnoreCase)]
    private static partial Regex ImageRequestRegex();
}
