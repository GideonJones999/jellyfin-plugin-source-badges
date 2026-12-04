using System.Collections.Concurrent;
using Jellyfin.Plugin.SourceBadges.Api;
using Jellyfin.Plugin.SourceBadges.Configuration;
using Jellyfin.Plugin.SourceBadges.Rules;
using Microsoft.Extensions.Logging;
using SkiaSharp;

namespace Jellyfin.Plugin.SourceBadges.Drawing;

/// <summary>
/// Draws a quarter-circle badge in one corner of an image, with an optional logo inside it.
/// </summary>
public class BadgeRenderer
{
    private readonly ConcurrentDictionary<string, (long Ticks, SKImage Image)> _logos = new();
    private readonly ILogger<BadgeRenderer> _logger;

    public BadgeRenderer(ILogger<BadgeRenderer> logger)
    {
        _logger = logger;
    }

    /// <summary>Last-write ticks of a logo file, or 0 if missing. Used in cache keys.</summary>
    public static long GetLogoVersion(string? logoField)
    {
        var logoPath = LogoStore.Resolve(logoField);
        if (string.IsNullOrEmpty(logoPath))
        {
            return 0;
        }

        try
        {
            return File.Exists(logoPath) ? File.GetLastWriteTimeUtc(logoPath).Ticks : 0;
        }
        catch (IOException)
        {
            return 0;
        }
        catch (UnauthorizedAccessException)
        {
            return 0;
        }
    }

    public byte[]? Render(byte[] source, string contentType, BadgeRule rule, PluginConfiguration config)
    {
        using var bitmap = SKBitmap.Decode(source);
        if (bitmap is null)
        {
            return null;
        }

        using (var canvas = new SKCanvas(bitmap))
        {
            Draw(canvas, bitmap.Width, bitmap.Height, rule, config);
            canvas.Flush();
        }

        var format = contentType.Contains("png", StringComparison.OrdinalIgnoreCase)
            ? SKEncodedImageFormat.Png
            : contentType.Contains("webp", StringComparison.OrdinalIgnoreCase)
                ? SKEncodedImageFormat.Webp
                : SKEncodedImageFormat.Jpeg;

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(format, 92);
        return data?.ToArray();
    }

    internal void Draw(SKCanvas canvas, int width, int height, BadgeRule rule, PluginConfiguration config)
    {
        var shortEdge = Math.Min(width, height);
        var radius = (float)(shortEdge * Math.Clamp(config.BadgeSize, 0.05, 0.9));

        var isRight = config.Position is "TopRight" or "BottomRight";
        var isBottom = config.Position is "BottomLeft" or "BottomRight";
        var corner = new SKPoint(isRight ? width : 0, isBottom ? height : 0);

        // Direction from the corner toward the image's interior.
        var dirX = isRight ? -1f : 1f;
        var dirY = isBottom ? -1f : 1f;

        // Thin dark rim so the edge reads on bright posters.
        var rimOpacity = Math.Clamp(config.RimOpacity, 0, 1);
        if (rimOpacity > 0)
        {
            using var rimPaint = new SKPaint
            {
                IsAntialias = true,
                Color = SKColors.Black.WithAlpha((byte)(rimOpacity * 255)),
                MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, radius * 0.03f)
            };
            canvas.DrawCircle(corner, radius * 1.045f, rimPaint);
        }

        using (var fill = new SKPaint { IsAntialias = true })
        {
            if (rule.Colors.Length >= 2)
            {
                fill.Shader = SKShader.CreateRadialGradient(
                    corner,
                    radius,
                    new[] { rule.Colors[0], rule.Colors[1] },
                    null,
                    SKShaderTileMode.Clamp);
            }
            else
            {
                fill.Color = rule.Colors[0];
            }

            canvas.DrawCircle(corner, radius, fill);
        }

        var logo = LoadLogo(rule.LogoPath);
        if (logo is null)
        {
            return;
        }

        // Fit the logo in a square centred 40% of the radius in from the corner on both axes.
        // The square's far corner sits at ~0.93r, so it stays inside the quarter-circle.
        var box = radius * 0.52f;
        var centerX = corner.X + (dirX * radius * 0.40f);
        var centerY = corner.Y + (dirY * radius * 0.40f);
        var scale = Math.Min(box / logo.Width, box / logo.Height);
        var drawW = logo.Width * scale;
        var drawH = logo.Height * scale;
        var dest = SKRect.Create(centerX - (drawW / 2f), centerY - (drawH / 2f), drawW, drawH);

        using var logoPaint = new SKPaint { IsAntialias = true };
        canvas.DrawImage(logo, dest, new SKSamplingOptions(SKCubicResampler.Mitchell), logoPaint);
    }

    private SKImage? LoadLogo(string? logoField)
    {
        var path = LogoStore.Resolve(logoField);
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        var version = GetLogoVersion(path);
        if (version == 0)
        {
            _logger.LogWarning("Source Badges: logo file not found or unreadable: {Path}", path);
            return null;
        }

        if (_logos.TryGetValue(path, out var cached) && cached.Ticks == version)
        {
            return cached.Image;
        }

        try
        {
            var image = SKImage.FromEncodedData(path);
            if (image is null)
            {
                _logger.LogWarning("Source Badges: could not decode logo {Path}", path);
                return null;
            }

            _logos[path] = (version, image);
            return image;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Source Badges: failed to load logo {Path}", path);
            return null;
        }
    }
}
