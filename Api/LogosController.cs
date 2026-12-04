using System.Text.RegularExpressions;
using MediaBrowser.Common.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SkiaSharp;

namespace Jellyfin.Plugin.SourceBadges.Api;

/// <summary>
/// Upload, list, preview and delete badge logos from the plugin's settings page.
/// Logos are stored as PNG files in the plugin's data folder.
/// </summary>
[ApiController]
[Route("SourceBadges/Logos")]
public partial class LogosController : ControllerBase
{
    private const long MaxBytes = 5 * 1024 * 1024;

    [HttpGet]
    [Authorize(Policy = Policies.RequiresElevation)]
    public ActionResult<IEnumerable<string>> List()
    {
        var folder = LogoStore.Folder;
        if (folder is null || !Directory.Exists(folder))
        {
            return Ok(Array.Empty<string>());
        }

        return Ok(Directory.EnumerateFiles(folder, "*.png")
            .Select(Path.GetFileNameWithoutExtension)
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
            .ToArray());
    }

    /// <summary>Serves a logo for the settings page preview. Logos aren't secret, so no sign-in is needed.</summary>
    [HttpGet("{name}")]
    [AllowAnonymous]
    public ActionResult Get([FromRoute] string name)
    {
        var path = LogoStore.PathFor(name);
        if (path is null || !System.IO.File.Exists(path))
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "no-cache";
        return PhysicalFile(path, "image/png");
    }

    [HttpPost("{name}")]
    [Authorize(Policy = Policies.RequiresElevation)]
    [RequestSizeLimit(MaxBytes)]
    public async Task<ActionResult> Upload([FromRoute] string name)
    {
        var path = LogoStore.PathFor(name);
        if (path is null)
        {
            return BadRequest("Logo names can only use letters, numbers, - and _.");
        }

        await using var buffer = new MemoryStream();
        await Request.Body.CopyToAsync(buffer).ConfigureAwait(false);
        if (buffer.Length == 0 || buffer.Length > MaxBytes)
        {
            return BadRequest("The file is empty or larger than 5 MB.");
        }

        // Accept any image Skia can read (PNG, JPEG, WebP...) and store it as PNG.
        using var image = SKImage.FromEncodedData(buffer.ToArray());
        if (image is null)
        {
            return BadRequest("That file isn't an image the server can read.");
        }

        using var png = image.Encode(SKEncodedImageFormat.Png, 100);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await System.IO.File.WriteAllBytesAsync(path, png.ToArray()).ConfigureAwait(false);
        return NoContent();
    }

    [HttpDelete("{name}")]
    [Authorize(Policy = Policies.RequiresElevation)]
    public ActionResult Delete([FromRoute] string name)
    {
        var path = LogoStore.PathFor(name);
        if (path is null || !System.IO.File.Exists(path))
        {
            return NotFound();
        }

        System.IO.File.Delete(path);
        return NoContent();
    }
}

/// <summary>Where uploaded logos live, and how a rule's logo field is turned into a file path.</summary>
public static partial class LogoStore
{
    public static string? Folder =>
        Plugin.Instance is null ? null : Path.Combine(Plugin.Instance.DataFolderPath, "logos");

    /// <summary>Path for an uploaded logo name, or null if the name isn't allowed.</summary>
    public static string? PathFor(string name)
    {
        var folder = Folder;
        if (folder is null || string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        name = name.Trim();
        if (name.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^4];
        }

        return SafeName().IsMatch(name) ? Path.Combine(folder, name + ".png") : null;
    }

    /// <summary>
    /// A rule's logo field is either the name of an uploaded logo (e.g. <c>moviesanywhere</c>)
    /// or a full path to a PNG on the server (e.g. <c>/config/badges/logo.png</c>).
    /// </summary>
    public static string? Resolve(string? logoField)
    {
        if (string.IsNullOrWhiteSpace(logoField))
        {
            return null;
        }

        return logoField.Contains('/', StringComparison.Ordinal) || logoField.Contains('\\', StringComparison.Ordinal)
            ? logoField
            : PathFor(logoField);
    }

    [GeneratedRegex("^[A-Za-z0-9_-]{1,64}$")]
    private static partial Regex SafeName();
}
