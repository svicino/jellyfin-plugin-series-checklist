using System.Globalization;
using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.SeriesChecklist.Services;

public sealed class SeriesEntry
{
    public int TmdbId { get; set; }
    public string Title { get; set; } = string.Empty;
    public int? Year { get; set; }
    public string? ReleaseDate { get; set; }

    /// <summary>Gets or sets one of: owned, digital, missing, unreleased.</summary>
    public string Status { get; set; } = "missing";
    public string? ItemId { get; set; }
    public string? PosterUrl { get; set; }
    public bool IsCurrent { get; set; }

    /// <summary>Gets or sets the role played, for actor filmographies.</summary>
    public string? Character { get; set; }

    /// <summary>Gets or sets what to search a store for, e.g. "Tremors Season 1".</summary>
    public string? SearchText { get; set; }

    /// <summary>Gets or sets the season number, for TV.</summary>
    public int? SeasonNumber { get; set; }

    /// <summary>Gets or sets how many of the season's aired episodes are in the library, for TV.</summary>
    public int? EpisodesHave { get; set; }

    /// <summary>Gets or sets how many of the season's episodes have aired, for TV.</summary>
    public int? EpisodesAired { get; set; }
}

public sealed class SeriesResult
{
    /// <summary>Gets or sets "series", "person" or "tv".</summary>
    public string Kind { get; set; } = "series";

    /// <summary>Gets or sets the season being viewed, for TV season pages.</summary>
    public int? CurrentSeason { get; set; }

    /// <summary>Gets or sets the episodes missing from the season being viewed, e.g. "E4 · The Key".</summary>
    public List<string> MissingEpisodes { get; set; } = new();

    /// <summary>Gets or sets the number of partly owned seasons, for TV.</summary>
    public int Partial { get; set; }
    public int CollectionId { get; set; }
    public string Name { get; set; } = string.Empty;
    public int Owned { get; set; }
    public int Digital { get; set; }
    public int Missing { get; set; }
    public int Unreleased { get; set; }
    public List<SeriesEntry> Movies { get; set; } = new();
}

/// <summary>Builds the in-order series list for a movie and checks each part against the library.</summary>
public sealed class ChecklistService
{
    private const string TmdbImageBase = "https://image.tmdb.org/t/p/w185";
    private readonly ILibraryManager _libraryManager;
    private readonly TmdbClient _tmdb;

    public ChecklistService(ILibraryManager libraryManager, TmdbClient tmdb)
    {
        _libraryManager = libraryManager;
        _tmdb = tmdb;
    }

    public async Task<SeriesResult?> GetForItemAsync(Guid itemId, CancellationToken ct)
    {
        var item = _libraryManager.GetItemById(itemId);
        if (item is Person person)
        {
            return await BuildPersonAsync(person, ct).ConfigureAwait(false);
        }

        if (item is Series show)
        {
            return await BuildTvAsync(show, null, ct).ConfigureAwait(false);
        }

        if (item is Season season && season.Series is not null)
        {
            return await BuildTvAsync(season.Series, season.IndexNumber, ct).ConfigureAwait(false);
        }

        if (item is not Movie)
        {
            return null;
        }

        int? collectionId = null;
        if (int.TryParse(item.GetProviderId("TmdbCollection"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var cid))
        {
            collectionId = cid;
        }
        else if (int.TryParse(item.GetProviderId(MetadataProvider.Tmdb), NumberStyles.Integer, CultureInfo.InvariantCulture, out var mid))
        {
            collectionId = await _tmdb.GetCollectionIdForMovieAsync(mid, ct).ConfigureAwait(false);
        }

        if (collectionId is null)
        {
            return null;
        }

        var currentTmdb = item.GetProviderId(MetadataProvider.Tmdb);
        return await BuildAsync(collectionId.Value, BuildLibraryIndex(), currentTmdb, ct).ConfigureAwait(false);
    }

    /// <summary>Every series that has at least one movie in the library, with gaps first.</summary>
    public async Task<List<SeriesResult>> GetAllAsync(CancellationToken ct)
    {
        var index = BuildLibraryIndex();
        var collectionIds = index.Values
            .Select(i => i.GetProviderId("TmdbCollection"))
            .Where(v => !string.IsNullOrEmpty(v))
            .Select(v => int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0)
            .Where(n => n > 0)
            .Distinct()
            .ToList();

        var tasks = collectionIds.Select(id => BuildAsync(id, index, null, ct));
        var results = await Task.WhenAll(tasks).ConfigureAwait(false);
        return results
            .Where(r => r is not null && r.Movies.Count > 1)
            .Select(r => r!)
            .OrderBy(r => r.Missing + r.Digital == 0)
            .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private async Task<SeriesResult?> BuildAsync(int collectionId, Dictionary<string, BaseItem> index, string? currentTmdb, CancellationToken ct)
    {
        var collection = await _tmdb.GetCollectionAsync(collectionId, ct).ConfigureAwait(false);
        if (collection is null)
        {
            return null;
        }

        var digitalTag = Plugin.Instance?.Configuration.DigitalTag ?? string.Empty;
        var today = DateTime.UtcNow.Date;
        var result = new SeriesResult { CollectionId = collection.Id, Name = collection.Name };

        var parts = collection.Parts
            .Where(p => p.MediaType is null || p.MediaType == "movie")
            .OrderBy(p => ParseDate(p.ReleaseDate) ?? DateTime.MaxValue)
            .ThenBy(p => p.Title, StringComparer.OrdinalIgnoreCase);

        foreach (var part in parts)
        {
            var key = part.Id.ToString(CultureInfo.InvariantCulture);
            var released = ParseDate(part.ReleaseDate);
            var entry = new SeriesEntry
            {
                TmdbId = part.Id,
                Title = part.Title,
                Year = released?.Year,
                ReleaseDate = part.ReleaseDate,
                PosterUrl = string.IsNullOrEmpty(part.PosterPath) ? null : TmdbImageBase + part.PosterPath,
                IsCurrent = key == currentTmdb,
                SearchText = part.Title + (released is null ? string.Empty : " " + released.Value.Year.ToString(CultureInfo.InvariantCulture))
            };

            AddEntry(result, entry, index, released, digitalTag, today);
        }

        return result;
    }

    private async Task<SeriesResult?> BuildPersonAsync(Person person, CancellationToken ct)
    {
        if (!int.TryParse(person.GetProviderId(MetadataProvider.Tmdb), NumberStyles.Integer, CultureInfo.InvariantCulture, out var personId))
        {
            return null;
        }

        var credits = await _tmdb.GetPersonMovieCreditsAsync(personId, ct).ConfigureAwait(false);
        if (credits is null)
        {
            return null;
        }

        var index = BuildLibraryIndex();
        var digitalTag = Plugin.Instance?.Configuration.DigitalTag ?? string.Empty;
        var today = DateTime.UtcNow.Date;
        var result = new SeriesResult { Kind = "person", CollectionId = personId, Name = person.Name };

        var roles = credits.Cast
            .Where(c => index.ContainsKey(c.Id.ToString(CultureInfo.InvariantCulture)) || IsRealRole(c))
            .GroupBy(c => c.Id)
            .Select(g => (Credit: g.First(), Characters: g.Select(c => c.Character).Where(c => !string.IsNullOrWhiteSpace(c)).Distinct().ToList()))
            .OrderBy(r => ParseDate(r.Credit.ReleaseDate) ?? DateTime.MaxValue)
            .ThenBy(r => r.Credit.Title, StringComparer.OrdinalIgnoreCase);

        foreach (var (credit, characters) in roles)
        {
            var released = ParseDate(credit.ReleaseDate);
            var entry = new SeriesEntry
            {
                TmdbId = credit.Id,
                Title = credit.Title,
                Year = released?.Year,
                ReleaseDate = credit.ReleaseDate,
                PosterUrl = string.IsNullOrEmpty(credit.PosterPath) ? null : TmdbImageBase + credit.PosterPath,
                Character = characters.Count == 0 ? null : string.Join(" / ", characters)
            };
            AddEntry(result, entry, index, released, digitalTag, today);
        }

        return result.Movies.Count == 0 ? null : result;
    }

    /// <summary>Every season of a TV show, with how many of its aired episodes are in the library.</summary>
    public async Task<SeriesResult?> BuildTvAsync(Series show, int? currentSeason, CancellationToken ct)
    {
        if (!int.TryParse(show.GetProviderId(MetadataProvider.Tmdb), NumberStyles.Integer, CultureInfo.InvariantCulture, out var tvId))
        {
            return null;
        }

        var tv = await _tmdb.GetTvAsync(tvId, ct).ConfigureAwait(false);
        if (tv is null)
        {
            return null;
        }

        var children = _libraryManager.GetItemList(new InternalItemsQuery
        {
            AncestorIds = new[] { show.Id },
            IncludeItemTypes = new[] { BaseItemKind.Episode, BaseItemKind.Season },
            Recursive = true,
            IsVirtualItem = false
        });

        var have = new Dictionary<int, HashSet<int>>();
        var seasonItems = new Dictionary<int, BaseItem>();
        foreach (var child in children)
        {
            if (child is Season s && s.IndexNumber is int sn)
            {
                seasonItems[sn] = s;
            }
            else if (child is Episode e && e.ParentIndexNumber is int season && e.IndexNumber is int first)
            {
                var set = have.TryGetValue(season, out var existing) ? existing : have[season] = new HashSet<int>();
                for (var n = first; n <= Math.Max(first, e.IndexNumberEnd ?? first); n++)
                {
                    set.Add(n);
                }
            }
        }

        var last = tv.LastEpisodeToAir;
        var result = new SeriesResult { Kind = "tv", CollectionId = tv.Id, Name = show.Name, CurrentSeason = currentSeason };
        foreach (var season in tv.Seasons.Where(x => x.SeasonNumber > 0).OrderBy(x => x.SeasonNumber))
        {
            var aired = last is null || season.SeasonNumber > last.SeasonNumber ? 0
                : season.SeasonNumber == last.SeasonNumber ? last.EpisodeNumber
                : season.EpisodeCount;
            var owned = have.TryGetValue(season.SeasonNumber, out var set) ? set.Count(n => n <= Math.Max(aired, season.EpisodeCount)) : 0;
            var year = ParseDate(season.AirDate)?.Year;
            var entry = new SeriesEntry
            {
                TmdbId = tv.Id,
                Title = "Season " + season.SeasonNumber.ToString(CultureInfo.InvariantCulture),
                Year = year,
                ReleaseDate = season.AirDate,
                SeasonNumber = season.SeasonNumber,
                EpisodesHave = owned,
                EpisodesAired = aired,
                PosterUrl = string.IsNullOrEmpty(season.PosterPath) ? null : TmdbImageBase + season.PosterPath,
                SearchText = show.Name + " Season " + season.SeasonNumber.ToString(CultureInfo.InvariantCulture),
                IsCurrent = season.SeasonNumber == currentSeason,
                ItemId = seasonItems.TryGetValue(season.SeasonNumber, out var si) ? si.Id.ToString("N", CultureInfo.InvariantCulture) : null
            };

            if (aired == 0 && owned == 0)
            {
                entry.Status = "unreleased";
                result.Unreleased++;
            }
            else if (owned >= aired)
            {
                entry.Status = "owned";
                result.Owned++;
            }
            else if (owned == 0)
            {
                entry.Status = "missing";
                result.Missing++;
            }
            else
            {
                entry.Status = "partial";
                result.Partial++;
            }

            result.Movies.Add(entry);
        }

        if (currentSeason is int cs && result.Movies.FirstOrDefault(m => m.SeasonNumber == cs) is { Status: "partial" or "missing" } current)
        {
            var detail = await _tmdb.GetTvSeasonAsync(tv.Id, cs, ct).ConfigureAwait(false);
            var owned = have.TryGetValue(cs, out var set) ? set : new HashSet<int>();
            var today = DateTime.UtcNow.Date;
            foreach (var ep in detail?.Episodes ?? new List<TmdbEpisode>())
            {
                var airDate = ParseDate(ep.AirDate);
                if (!owned.Contains(ep.EpisodeNumber) && airDate is not null && airDate <= today)
                {
                    result.MissingEpisodes.Add("E" + ep.EpisodeNumber.ToString(CultureInfo.InvariantCulture) + (string.IsNullOrWhiteSpace(ep.Name) ? string.Empty : " · " + ep.Name));
                }
            }
        }

        return result.Movies.Count == 0 ? null : result;
    }

    /// <summary>Leaves out documentaries, appearances as themselves, uncredited or unnamed bits, barely-known titles and rumoured projects with no date.</summary>
    internal static bool IsRealRole(TmdbCastCredit credit)
    {
        const int Documentary = 99;
        if (credit.GenreIds.Contains(Documentary) || string.IsNullOrEmpty(credit.ReleaseDate))
        {
            return false;
        }

        // No named role, or so obscure that hardly anyone on TMDb has rated it.
        var character = credit.Character ?? string.Empty;
        if (string.IsNullOrWhiteSpace(character) || credit.VoteCount < 3)
        {
            return false;
        }

        if (character.Contains("uncredited", StringComparison.OrdinalIgnoreCase)
            || character.Contains("archive footage", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var first = character.Split(new[] { ' ', '(', ',' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;
        return !(first.Equals("Self", StringComparison.OrdinalIgnoreCase)
            || first.Equals("Himself", StringComparison.OrdinalIgnoreCase)
            || first.Equals("Herself", StringComparison.OrdinalIgnoreCase)
            || first.Equals("Themselves", StringComparison.OrdinalIgnoreCase));
    }

    private static void AddEntry(SeriesResult result, SeriesEntry entry, Dictionary<string, BaseItem> index, DateTime? released, string digitalTag, DateTime today)
    {
        if (index.TryGetValue(entry.TmdbId.ToString(CultureInfo.InvariantCulture), out var owned))
        {
            entry.ItemId = owned.Id.ToString("N", CultureInfo.InvariantCulture);
            var isDigital = !string.IsNullOrEmpty(digitalTag)
                && owned.Tags.Any(t => string.Equals(t, digitalTag, StringComparison.OrdinalIgnoreCase));
            entry.Status = isDigital ? "digital" : "owned";
        }
        else if (released is null || released > today)
        {
            entry.Status = "unreleased";
        }

        switch (entry.Status)
        {
            case "owned": result.Owned++; break;
            case "digital": result.Digital++; break;
            case "unreleased": result.Unreleased++; break;
            default: result.Missing++; break;
        }

        result.Movies.Add(entry);
    }

    /// <summary>TMDb movie id -> library movie. A physical copy wins over a digital-tagged one.</summary>
    internal Dictionary<string, BaseItem> BuildLibraryIndex()
    {
        var digitalTag = Plugin.Instance?.Configuration.DigitalTag ?? string.Empty;
        var movies = _libraryManager.GetItemList(new InternalItemsQuery
        {
            IncludeItemTypes = new[] { BaseItemKind.Movie },
            Recursive = true,
            IsVirtualItem = false
        });

        var index = new Dictionary<string, BaseItem>(StringComparer.Ordinal);
        foreach (var movie in movies)
        {
            var tmdb = movie.GetProviderId(MetadataProvider.Tmdb);
            if (string.IsNullOrEmpty(tmdb))
            {
                continue;
            }

            var isDigital = !string.IsNullOrEmpty(digitalTag)
                && movie.Tags.Any(t => string.Equals(t, digitalTag, StringComparison.OrdinalIgnoreCase));
            if (!index.ContainsKey(tmdb) || !isDigital)
            {
                index[tmdb] = movie;
            }
        }

        return index;
    }

    internal static DateTime? ParseDate(string? value)
        => DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var d) ? d : null;
}
