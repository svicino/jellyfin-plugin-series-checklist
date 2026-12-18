# Series Checklist for Jellyfin

Figure out which movies you still need to buy.

**Series Checklist** shows you the gaps in your movie collection:

- On a **movie page**, every movie in that film series, in release order, marked as owned or missing.
- On an **actor page**, that actor's movies, marked the same way.
- On a **TV show or season page**, every season, marked complete, partial (with the missing episodes) or missing.
- On a **"What we're missing" page**, every movie missing from the series you've started, all at once or grouped
  by series, actor, genre or decade, ready to copy as a shopping list.
- In **TV and phone apps** such as Swiftfin, the series checklist appears at the top of the movie's description.
- Every movie you don't have gets an **Amazon** link that searches for it on DVD (or Blu-ray, 4K or any format),
  optionally with your Amazon Associates tag.

![A movie series row](docs/series-row.jpg)

| Badge | Meaning |
| --- | --- |
| **Have it** | It's in your library. Click it to open it. |
| **Digital only** | It's in your library but tagged as a digital copy (for example, a placeholder for a movie you own on Apple TV), so you have no disc yet. |
| **Need it** | You don't have it. Click it to open it on TMDb. |
| **Not out yet** | No release date yet, or it isn't out yet. |

## Features

### Movie and actor pages

- **Movie pages** get a row with the whole series in release order, numbered, with the current movie highlighted
  and a summary like "3 of 5 on disc · 2 to buy".
- **Actor pages** get "Movies with <name>": the actor's movies in release order with the role they played.
  Documentaries, appearances as themselves, uncredited bits, very obscure titles and unannounced projects are
  left out (anything you own always shows).
- Each row has **Only what I need** (hides what you already have), **Copy need list** (copies the missing titles
  to your clipboard) and a link to the "What we're missing" page.

![Actor filmography row](docs/actor-row.jpg)

### TV shows

Show and season pages get a row of every season (specials left out), using TMDb's season list and counting only
episodes that have already aired:

| Badge | Meaning |
| --- | --- |
| **Have it** | You have every aired episode of the season. |
| **8 of 13 eps** | You have some of the season. |
| **Need it** | You have none of it. |
| **Not out yet** | The season hasn't started airing. |

On a season page, the season you're on is highlighted and the episodes you're missing from it are listed by
number and title ("E15 · Yurty Rotten Scoundrels"). Amazon links search for "<show> Season N" in your format.
Episode numbers are matched the way Jellyfin numbers them, so a show whose files use a different order from
TMDb (DVD order, for example) can show the wrong episodes as missing.

### "What we're missing" page

Open it with the checklist button in Jellyfin's top bar, next to search. Every signed-in user can use it, not just admins.

![What we're missing page](docs/missing-page.jpg)

| Tab | Shows |
| --- | --- |
| **All** | Every missing movie from the series you've started, as a poster grid. Each says why it's there, such as "#3 of 5 in The Matrix Collection". Sort by title, newest, oldest or most connections. |
| **By series** | Each series you've started, with "have 2 of 5 · 3 to get", and its missing movies in order. |
| **By actor** | Actors who star in at least 3 of your movies (change it to 2, 4 or 5), the ones you collect most first, with their other well-known movies (100+ votes on TMDb) where they have a leading role. |
| **By genre** | The missing movies grouped by genre. |
| **By decade** | The missing movies grouped by decade. |
| **TV seasons** | Every show with seasons you don't fully have, with partial and missing seasons and Amazon links. |

On every tab:
- **Search** by title, series or actor.
- Choose whether to show **digital-only copies** and movies that are **not out yet**.
- **Copy this list** copies whatever view you're looking at, grouped the same way.

**Include actors' other movies** mixes the actor movies into the All, genre and decade views as well. It's off
by default because it can add thousands of titles.

The page works on a phone too, so you can pull it up in the store.

### In TV and phone apps (Swiftfin, Android TV, mobile)

Native apps can't run the web client's script, so they can't show the rows or the top-bar button. They do show
an item's description, so for those apps the plugin adds the checklist to the top of movie, actor, show and
season descriptions:

```
Aladdin Collection: 1 of 3 on disc, 2 to buy.
✓ 1. Aladdin (1992) ← this one
✗ 2. The Return of Jafar (1994)
✗ 3. Aladdin and the King of Thieves (1996)

In the boorish city of Agrabah, kind-hearted street urchin Aladdin...
```

✓ have it · ✗ need it · ◇ digital only · ◐ partial season · ○ not out yet. Series with more than 15 movies list only the ones you
don't have. An actor's biography starts with the movies of theirs you don't have (up to 25).

Apps are recognised by the client name they sign in with, so it works whatever format their requests use. Tools
using an API key always get the real description. If an app saves an item back (an "edit metadata" screen), the
added text is taken out before Jellyfin stores it.

This only changes what the server sends to those apps. Nothing is saved to your library, and the web client
(and apps that wrap it, like Jellyfin Media Player) keep the normal description. Apps that copy descriptions
when they sync, such as Infuse, only see updates when they re-sync. Turn it off with **Add the checklist to
descriptions in TV and phone apps**.

### Amazon links

Every movie you don't have (Need it, Digital only and Not out yet) gets an **Amazon ↗** link everywhere it
appears: the movie and actor rows, the "What we're missing" page and the Dashboard list. The link opens an Amazon
search for the title, year and format (for example "Fast X 2023 DVD") in the Movies & TV department.

In the settings you can:
- choose the **format** (DVD, Blu-ray, 4K UHD or any);
- choose the **Amazon store** (amazon.com, amazon.co.uk, amazon.ca and so on);
- add your **Amazon Associates tracking ID** (for example `yourname-20`).

With a tracking ID, the links carry your affiliate tag and every page with links shows the disclosure Amazon
requires: "As an Amazon Associate, the owner of this server earns from qualifying purchases." With no ID, the
links are plain Amazon searches. The plugin ships with no ID, so nobody's tag is added unless the server's admin
adds one. Turn the links off entirely with **Show an Amazon link on movies you don't have**.

If you use your own tag, keep Amazon's rules in mind: your own purchases through your link don't earn commission,
and Amazon may ask you to list where your links appear.

### Admin shopping list and settings

**Dashboard → Series Checklist** has the series list (with a **Copy shopping list** button) and the plugin's settings.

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
4. Reload Jellyfin in your browser. Open any movie that's part of a series, or click the checklist button in the top bar.

Updates show up in the Catalog like any other plugin.

### Manual install

1. Download the zip from the [latest release](https://github.com/svicino/jellyfin-plugin-series-checklist/releases/latest).
2. Unzip it into a folder named `SeriesChecklist_<version>` inside Jellyfin's `plugins` directory (for example
   `/var/lib/jellyfin/plugins/SeriesChecklist_1.5.0.0/` on Linux).
3. Make sure the Jellyfin user owns the folder.
4. Restart Jellyfin.

### Uninstall

Remove it from **Dashboard → Plugins** and restart Jellyfin. The plugin never changes any files on disk, so
nothing is left behind.

## Settings

Dashboard → Series Checklist, below the shopping list:

| Setting | Default | |
| --- | --- | --- |
| Show the series row on movie pages | On | Turns off the movie and actor rows and the top-bar button (reload the browser afterwards). The "What we're missing" page still works at `/SeriesChecklist/MissingPage`. |
| Add the checklist to descriptions in TV and phone apps | On | See above. |
| Digital copy tag | `Apple TV` | Movies with this tag count as **Digital only** instead of **Have it**. Leave it empty to count everything as owned. |
| Show an Amazon link on movies you don't have | On | Adds the Amazon links described above. |
| Format to look for | DVD | DVD, Blu-ray, 4K UHD or Any. |
| Amazon store | `www.amazon.com` | The Amazon site to search, such as `www.amazon.co.uk`. |
| Amazon Associates tracking ID | empty | Your affiliate tag. Empty gives plain links and no disclosure. |
| TMDb language | `en-US` | Language for titles. |
| TMDb API key | empty | Optional. Empty uses the key built into Jellyfin's own TMDb metadata provider. |

## Where it shows up

The rows and the top-bar button come from a small script that runs in **Jellyfin's web client**. They show in a
browser and in apps that wrap the web client (Jellyfin Media Player, the desktop apps). Native TV and phone apps
(Swiftfin, Android TV, Roku and so on) don't run web scripts and won't show them; they get the checklist in the
description instead (see above).

The "What we're missing" page is a normal web page, so it works in any browser where you're signed in to
Jellyfin, including on a phone.

## How quickly it updates

| Change | When it shows |
| --- | --- |
| You add a movie or episode to Jellyfin | As soon as Jellyfin's library scan picks it up. The "What we're missing" page may lag up to 15 minutes; its **Refresh** button updates it at once. |
| TMDb adds a movie to a series, a season or an episode | Within 12 hours (TMDb answers are cached that long). **Refresh**, or restarting Jellyfin, makes it immediate. |
| A release or air date passes | Also within 12 hours. |
| Descriptions in apps like Swiftfin | Built each time the app opens the item, so they show whatever the plugin knows at that moment. |

## How it works

- Series come from TMDb collections, using the TMDb collection id Jellyfin already stores on each movie.
- Actor filmographies come from TMDb movie credits; TV seasons from TMDb's show and season details.
- TMDb responses are cached in memory for 12 hours, and the "What we're missing" list for 15 minutes.
  **Refresh** on that page (or **Refresh from TMDb** in the Dashboard) clears the cache; only admins can do this.
- The first load of the "What we're missing" page asks TMDb about every series and actor, so it can take several
  seconds. After that it loads right away.
- The plugin adds a `<script>` tag to the web client's `index.html` as it's served, using server middleware. No
  files on disk are modified, so Jellyfin upgrades keep working and uninstalling leaves nothing behind.

### API

| Endpoint | Access | Returns |
| --- | --- | --- |
| `GET /SeriesChecklist/Item/{itemId}` | Signed-in user | The series for a movie, the filmography for a person, or the seasons for a show or season (`Kind` is `series`, `person` or `tv`). Returns 204 when there's nothing to show. |
| `GET /SeriesChecklist/All` | Signed-in user | Every series with at least one movie in the library, series with gaps first. |
| `GET /SeriesChecklist/Missing?minActorMovies=3` | Signed-in user | Every missing movie from series you've started and from actors you collect, with the series and actors each one belongs to. |
| `GET /SeriesChecklist/Describe/{itemId}` | Admin | The text TV and phone apps get for an item, as plain text. |
| `GET /SeriesChecklist/Shop` | Signed-in user | The Amazon link settings the pages use. |
| `POST /SeriesChecklist/ClearCache` | Admin | Clears the TMDb cache. |
| `GET /SeriesChecklist/MissingPage` | Anyone | The "What we're missing" page (static HTML, no data until you sign in). |
| `GET /SeriesChecklist/checklist.js` | Anyone | The web-client script. |

The page uses the web client's saved sign-in from the same browser, and calls the API with it.

## Building

Needs the .NET 10 SDK.

```
dotnet build Jellyfin.Plugin.SeriesChecklist -c Release
```

The plugin is `Jellyfin.Plugin.SeriesChecklist/bin/Release/net10.0/Jellyfin.Plugin.SeriesChecklist.dll`.

To publish a release:
1. Bump the version in `dist/meta.json` and the `.csproj`.
2. Run `./release.sh`. It builds the zip in `release/` and adds the version to `manifest.json`.
3. Commit and push.
4. Create a GitHub release `v<version>` with that zip attached.

`deploy.sh` is a helper for copying a build straight into a Jellyfin server running in a Proxmox container. It
reads its settings from `deploy.env`.

## Changelog

- **1.5.0.0**: TV shows: show and season pages, app descriptions and a TV seasons tab list every season as
  complete, partial (with missing episodes) or missing. Apps like Swiftfin are recognised however they identify
  themselves; API-key tools always get the real description; the added text is stripped from item updates.
- **1.4.0.0**: TV and phone apps (Swiftfin and others) get the series checklist at the top of movie descriptions,
  and an actor's missing movies at the top of their biography.
- **1.3.0.0**: Amazon links on every movie you don't have, with a choice of format and store and an optional
  Amazon Associates tracking ID (with the required disclosure).
- **1.2.0.0**: "What we're missing" page for every user, with All, series, actor, genre and decade views, search,
  filters and copy. Checklist button in the top bar.
- **1.1.0.0**: Actor pages list the actor's movies. **Only what I need** and **Copy need list** buttons on each row.
- **1.0.0.0**: Series row on movie pages and a shopping list in the Dashboard.

## License

GPL-3.0, like Jellyfin. See [LICENSE](LICENSE).

This product uses the TMDB API but is not endorsed or certified by TMDB.
