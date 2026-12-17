using System.Globalization;
using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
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
}

public sealed class SeriesResult
{
    /// <summary>Gets or sets "series" or "person".</summary>
    public string Kind { get; set; } = "series";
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
                IsCurrent = key == currentTmdb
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
