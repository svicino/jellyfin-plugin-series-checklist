# Series Checklist for Jellyfin

Figure out which movies you still need to buy.

**Series Checklist** adds a row to Jellyfin's movie and actor pages listing every movie in that film series (or
that actor's filmography) in release order, and marks each one so you can see the gaps in your collection at a glance.

![A movie series row](docs/series-row.png)

| Badge | Meaning |
| --- | --- |
| **Have it** | It's in your library. Click it to open it. |
| **Digital only** | It's in your library but tagged as a digital copy (for example, a placeholder for a movie you own on Apple TV), so you have no disc yet. |
| **Need it** | You don't have it. Click it to open it on TMDb. |
| **Not out yet** | No release date yet, or it isn't out yet. |

## Features

- **Movie pages:** the whole series in release order, numbered, with the current movie highlighted and a
  summary like "3 of 5 on disc · 2 to buy".
- **Actor pages:** "Movies with <name>", the actor's movies with the role they played. Documentaries,
  appearances as themselves, uncredited bits, very obscure titles and unannounced projects are left out
  (anything you own always shows).
- **Only what I need** button on each row hides what you already have.
- **Copy need list** button on each row copies the missing titles to your clipboard.
- **Shopping list page** (Dashboard → Series Checklist): every series you own at least one movie from, with gaps
  first and a **Copy shopping list** button for the whole lot.

![Actor filmography row](docs/actor-row.png)

![Shopping list page](docs/shopping-list.png)

## Requirements

- Jellyfin **12.x** (built against 12.4, .NET 10).
- Movies matched with TMDb metadata (Jellyfin's default). The plugin uses each movie's TMDb id and TMDb collection id.
- The server needs outbound internet access to `api.themoviedb.org`. Posters for movies you don't own load from
  `image.tmdb.org` in your browser.

## Install

1. In Jellyfin, go to **Dashboard → Plugins → Repositories** (in some versions **Catalog → ⚙ Settings**) and add a repository:
   - Name: `Series Checklist`
   - URL: `https://raw.githubusercontent.com/svicino/jellyfin-plugin-series-checklist/main/manifest.json`
2. Open the **Catalog**, find **Series Checklist** under General, and install it.
3. Restart Jellyfin.
4. Reload Jellyfin in your browser, then open any movie that's part of a series.

### Manual install

Download the zip from the [latest release](https://github.com/svicino/jellyfin-plugin-series-checklist/releases/latest),
unzip it into a folder named `SeriesChecklist_<version>` inside Jellyfin's `plugins` directory (for example
`/var/lib/jellyfin/plugins/SeriesChecklist_1.1.0.0/` on Linux), make sure the Jellyfin user owns it, and restart Jellyfin.

## Settings

Dashboard → Series Checklist, below the shopping list:

| Setting | Default | |
| --- | --- | --- |
| Show the series row on movie pages | On | Turns the movie- and actor-page rows on or off (reload the browser afterwards). |
| Digital copy tag | `Apple TV` | Movies with this tag count as **Digital only** instead of **Have it**. Leave it empty to count everything as owned. |
| TMDb language | `en-US` | Language for titles. |
| TMDb API key | empty | Optional. Empty uses the key built into Jellyfin's own TMDb metadata provider. |

## Where it shows up

The rows are added by a small script that runs in **Jellyfin's web client**, so they show in a browser and in
apps that wrap the web client (Jellyfin Media Player, the desktop apps). Native TV and phone apps (Android TV,
Swiftfin, Roku and so on) don't run web scripts and won't show them.

## How it works

- Series come from TMDb collections, using the TMDb collection id Jellyfin already stores on each movie. Actor
  filmographies come from TMDb movie credits. TMDb responses are cached in memory for 12 hours. The
  **Refresh from TMDb** button on the shopping list page clears the cache.
- The plugin adds a `<script>` tag to the web client's `index.html` as it's served, using server middleware.
  No files on disk are modified, so Jellyfin upgrades keep working and uninstalling leaves nothing behind.

### API

All endpoints need a signed-in user.

- `GET /SeriesChecklist/Item/{itemId}`: the series for a movie, or the filmography for a person (`Kind` is
  `series` or `person`). Returns 204 when there's nothing to show.
- `GET /SeriesChecklist/All`: every series with at least one movie in the library, series with gaps first.
- `POST /SeriesChecklist/ClearCache`: clear the TMDb cache (admin only).

## Building

Needs the .NET 10 SDK.

```
dotnet build Jellyfin.Plugin.SeriesChecklist -c Release
```

The plugin is `Jellyfin.Plugin.SeriesChecklist/bin/Release/net10.0/Jellyfin.Plugin.SeriesChecklist.dll`.

To publish a release, bump the version in `dist/meta.json` and the `.csproj`, then run `./release.sh`. It builds
the zip in `release/` and adds the version to `manifest.json`. Commit and push, then create a GitHub release
`v<version>` with that zip attached. `deploy.sh` is a helper for copying a build straight into a Jellyfin server
running in a Proxmox container; it reads its settings from `deploy.env`.

## License

GPL-3.0, like Jellyfin. See [LICENSE](LICENSE).

This product uses the TMDB API but is not endorsed or certified by TMDB.
