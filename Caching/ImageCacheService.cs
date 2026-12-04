using System.Security.Cryptography;
using System.Text;
using MediaBrowser.Common.Configuration;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SourceBadges.Caching;

/// <summary>Disk cache of badged images, so each poster size is only drawn once.</summary>
public class ImageCacheService
{
    private readonly string _cacheRoot;
    private readonly ILogger<ImageCacheService> _logger;

    public ImageCacheService(IApplicationPaths applicationPaths, ILogger<ImageCacheService> logger)
    {
        _logger = logger;
        _cacheRoot = Path.Combine(applicationPaths.CachePath, "sourcebadges");
        Directory.CreateDirectory(_cacheRoot);
    }

    public static string BuildKey(params object?[] parts)
    {
        var text = string.Join('|', parts.Select(p => Convert.ToString(p, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    public (byte[] Bytes, string ContentType)? Get(string key, int expirationHours)
    {
        try
        {
            var path = Directory.EnumerateFiles(_cacheRoot, key + ".*").FirstOrDefault();
            if (path is null)
            {
                return null;
            }

            if (expirationHours > 0 && (DateTime.UtcNow - File.GetLastWriteTimeUtc(path)).TotalHours > expirationHours)
            {
                File.Delete(path);
                return null;
            }

            return (File.ReadAllBytes(path), ContentTypeFor(path));
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Source Badges cache read failed for {Key}", key);
            return null;
        }
    }

    public void Set(string key, byte[] data, string contentType)
    {
        try
        {
            var path = Path.Combine(_cacheRoot, key + ExtensionFor(contentType));
            var temp = path + ".tmp";
            File.WriteAllBytes(temp, data);
            File.Move(temp, path, true);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Source Badges cache write failed for {Key}", key);
        }
    }

    private static string ExtensionFor(string contentType)
    {
        if (contentType.Contains("png", StringComparison.OrdinalIgnoreCase))
        {
            return ".png";
        }

        return contentType.Contains("webp", StringComparison.OrdinalIgnoreCase) ? ".webp" : ".jpg";
    }

    private static string ContentTypeFor(string path)
    {
        return Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => "image/jpeg"
        };
    }
}
