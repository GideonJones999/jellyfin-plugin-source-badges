# Source Badges for Jellyfin

A Jellyfin 12 plugin that puts a small quarter-circle badge in a corner of the poster for movies that match a rule, for example to show which movies are streamed from another service rather than stored on the server.

The badge is drawn onto the image as the server sends it, so it shows up in every Jellyfin app: web, desktop, phone, Android/Google TV, Fire TV, Roku and Apple TV. Your poster files are never changed; disabling the plugin brings the original posters back.

## Install

1. In Jellyfin, go to **Dashboard → Plugins → Repositories** (or the repositories tab of the plugin catalog) and add a repository:
   - Name: `Source Badges`
   - URL: `https://raw.githubusercontent.com/GideonJones999/jellyfin-plugin-source-badges/main/manifest.json`
2. Open the **Catalog**, find **Source Badges**, and install it.
3. Restart Jellyfin when it asks.

Updates published here show up in Jellyfin like any other plugin update.

Requires Jellyfin 12.x.

## Set up

Open **Dashboard → Plugins → Source Badges**.

**Logos.** Upload an image and give it a name, e.g. `moviesanywhere`. A white logo on a transparent background (PNG) looks best on the colored badge. Logos are stored on your server, outside the plugin folder, so they survive plugin updates.

**Rules.** One per line, in the form `match | color | logo`. The first rule that matches a movie wins.

| Part | Examples | Meaning |
|---|---|---|
| match | `path:.strm`, `path:/MoviesAnywhere/` | The text appears in the movie's file path. `path:.strm` badges every `.strm` movie. |
| | `tag:MoviesAnywhere` | The movie has that tag (set in Jellyfin's metadata editor). |
| color | `#9622D2` | One color for the badge. |
| | `#9622D2,#37BCF8` | Two colors: a gradient from the corner outward. |
| logo | `moviesanywhere` | The name of an uploaded logo (optional). A full path to a PNG on the server also works. |

Lines starting with `//` are ignored.

Example:

```
path:.strm | #9622D2,#37BCF8 | moviesanywhere
```

**Other settings:** which corner (top left by default, clear of the watched checkmark), badge size (0.18 by default; 0.30 is large), a soft edge shadow for bright posters, and which image types to badge (posters only by default).

## Apps showing the old poster

Jellyfin tells apps to keep a poster for up to a year. An app that already showed a movie without the badge keeps showing that copy until its cache is cleared. After installing, clear the Jellyfin app's cache once on each device (Android/Google TV: Settings → Apps → Jellyfin → Clear cache; browser: hard refresh).

Movies added later that match a `path:` rule have the badge from their first appearance. Adding a `tag:` to a movie whose poster an app has already shown needs another cache clear on that device, which is the main reason to prefer `path:` rules.

## Building

```
dotnet build -c Release -p:JellyfinTarget=12
```

Needs the .NET 10 SDK. `-p:JellyfinTarget=10.11` builds for Jellyfin 10.11 instead (.NET 9 SDK); the catalog only publishes the Jellyfin 12 build.

Releases are automatic: when the `<Version>` in `Jellyfin.Plugin.SourceBadges.csproj` changes on `main`, the Release workflow builds the plugin, publishes a GitHub release and adds it to `manifest.json`.

## License

GPL-3.0. The image-interception approach is adapted from [Jellyfin Quality Overlay](https://github.com/obxidion/Jellyfin-Quality-Overlay).
