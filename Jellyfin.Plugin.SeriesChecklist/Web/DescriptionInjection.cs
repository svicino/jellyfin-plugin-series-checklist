using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.SeriesChecklist.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SeriesChecklist.Web;

/// <summary>
/// For apps that don't run the web client's script (Swiftfin, Android TV, phone apps), adds the series checklist
/// to the top of a movie's description, and an actor's missing movies to their biography. Only the response is
/// changed; nothing is saved to the database.
/// </summary>
public partial class DescriptionInjectionMiddleware
{
    private const int ListAllUpTo = 15;

    /// <summary>Invisible separator wrapped around the added text, so it can be recognised and stripped.</summary>
    internal const char Marker = '\u2063';
    private const int MaxActorMovies = 25;
    private readonly RequestDelegate _next;

    public DescriptionInjectionMiddleware(RequestDelegate next) => _next = next;

    [GeneratedRegex(@"/(?:Users/[^/]+/)?Items/(?<id>[0-9a-fA-F]{32}|[0-9a-fA-F-]{36})/?$", RegexOptions.IgnoreCase)]
    private static partial Regex SingleItemPath();

    [GeneratedRegex(@"/(?:Users/[^/]+/)?Items/?$", RegexOptions.IgnoreCase)]
    private static partial Regex ItemListPath();

    [GeneratedRegex(@"Client=""?(?<c>[^"",]*)", RegexOptions.IgnoreCase)]
    private static partial Regex ClientName();

    public async Task InvokeAsync(HttpContext context)
    {
        if (HttpMethods.IsPost(context.Request.Method) && SingleItemPath().IsMatch(context.Request.Path.Value ?? string.Empty))
        {
            await StripFromUpdateAsync(context.Request).ConfigureAwait(false);
            await _next(context).ConfigureAwait(false);
            return;
        }

        if (!ShouldHandle(context.Request))
        {
            await _next(context).ConfigureAwait(false);
            return;
        }

        context.Request.Headers.Remove("Accept-Encoding");
        context.Request.Headers.Remove("If-None-Match");
        context.Request.Headers.Remove("If-Modified-Since");

        var original = context.Response.Body;
        await using var buffer = new MemoryStream();
        context.Response.Body = buffer;
        try
        {
            await _next(context).ConfigureAwait(false);
        }
        finally
        {
            context.Response.Body = original;
        }

        var bytes = buffer.ToArray();
        var isJson = IsNativeApp(context)
            && context.Response.StatusCode == StatusCodes.Status200OK
            && (context.Response.ContentType?.Contains("json", StringComparison.OrdinalIgnoreCase) ?? false);
        if (isJson)
        {
            try
            {
                var changed = await RewriteAsync(context, bytes).ConfigureAwait(false);
                if (changed is not null)
                {
                    bytes = changed;
                    context.Response.Headers.Remove("ETag");
                }
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or HttpRequestException)
            {
                context.RequestServices.GetService<ILogger<DescriptionInjectionMiddleware>>()
                    ?.LogDebug(ex, "Series Checklist: left the description unchanged");
            }
        }

        context.Response.ContentLength = bytes.Length;
        await original.WriteAsync(bytes).ConfigureAwait(false);
    }

    private static bool ShouldHandle(HttpRequest request)
    {
        if (!HttpMethods.IsGet(request.Method) || Plugin.Instance?.Configuration.AppDescriptions == false)
        {
            return false;
        }

        var path = request.Path.Value ?? string.Empty;
        var single = SingleItemPath().IsMatch(path);
        var oneOfList = ItemListPath().IsMatch(path)
            && request.Query.TryGetValue("ids", out var ids)
            && ids.ToString().Split(',', StringSplitOptions.RemoveEmptyEntries).Length == 1;
        if (!single && !oneOfList)
        {
            return false;
        }

        return true;
    }

    /// <summary>
    /// True for apps that can't run the web client's script. Checked after the request is authenticated, using the
    /// client name Jellyfin recorded for the session, so it works however the app formats its headers.
    /// </summary>
    private static bool IsNativeApp(HttpContext context)
    {
        // Scripts and tools using an API key get the real description.
        if (string.Equals(context.User?.FindFirst("Jellyfin-IsApiKey")?.Value, "true", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        // The name the app gives in this request, else the one Jellyfin recorded for its session.
        var request = context.Request;
        var auth = request.Headers["Authorization"].ToString() + " " + request.Headers["X-Emby-Authorization"].ToString();
        var client = ClientName().Match(auth).Groups["c"].Value.Trim();
        if (string.IsNullOrEmpty(client))
        {
            client = context.User?.FindFirst("Jellyfin-Client")?.Value;
        }

        if (string.IsNullOrEmpty(client))
        {
            // Last resort: the app's user agent, e.g. "Swiftfin/3 CFNetwork/...".
            var agent = context.Request.Headers.UserAgent.ToString();
            return agent.StartsWith("Swiftfin", StringComparison.OrdinalIgnoreCase)
                || agent.Contains("Findroid", StringComparison.OrdinalIgnoreCase);
        }

        // The web client (and apps that wrap it) already shows the rows, so leave its descriptions alone.
        return !(client.Contains("Web", StringComparison.OrdinalIgnoreCase)
            || client.Contains("Media Player", StringComparison.OrdinalIgnoreCase)
            || client.Contains("Desktop", StringComparison.OrdinalIgnoreCase));
    }

    private static async Task<byte[]?> RewriteAsync(HttpContext context, byte[] body)
    {
        var root = JsonNode.Parse(body);
        if (root is not JsonObject obj)
        {
            return null;
        }

        JsonObject? item = obj;
        if (Get(obj, "Items") is JsonArray items)
        {
            item = items.Count == 1 ? items[0] as JsonObject : null;
        }

        if (item is null
            || Get(item, "Type")?.GetValue<string>() is not ("Movie" or "Person" or "Series" or "Season")
            || !Guid.TryParse(Get(item, "Id")?.GetValue<string>(), out var id))
        {
            return null;
        }

        var checklist = context.RequestServices.GetRequiredService<ChecklistService>();
        var result = await checklist.GetForItemAsync(id, context.RequestAborted).ConfigureAwait(false);
        var text = result is null ? null : Describe(result);
        if (text is null)
        {
            return null;
        }

        var key = item.ContainsKey("overview") && !item.ContainsKey("Overview") ? "overview" : "Overview";
        var overview = item[key]?.GetValue<string>();
        var block = Marker + text + Marker;
        item[key] = string.IsNullOrWhiteSpace(overview) ? block : block + "\n\n" + overview;
        return Encoding.UTF8.GetBytes(root.ToJsonString());
    }

    /// <summary>If an app saves an item it read from us, take the added checklist back out before Jellyfin stores it.</summary>
    private static async Task StripFromUpdateAsync(HttpRequest request)
    {
        if (!(request.ContentType?.Contains("json", StringComparison.OrdinalIgnoreCase) ?? false))
        {
            return;
        }

        request.EnableBuffering();
        using var reader = new StreamReader(request.Body, Encoding.UTF8, leaveOpen: true);
        var body = await reader.ReadToEndAsync().ConfigureAwait(false);
        request.Body.Position = 0;
        if (body.IndexOf(Marker) < 0 && body.IndexOf("\\u2063", StringComparison.OrdinalIgnoreCase) < 0)
        {
            return;
        }

        if (JsonNode.Parse(body) is not JsonObject obj)
        {
            return;
        }

        foreach (var key in new[] { "Overview", "overview" })
        {
            if (obj[key] is JsonValue v && v.TryGetValue<string>(out var text))
            {
                obj[key] = StripBlock(text);
            }
        }

        var bytes = Encoding.UTF8.GetBytes(obj.ToJsonString());
        request.Body = new MemoryStream(bytes);
        request.ContentLength = bytes.Length;
    }

    internal static string StripBlock(string text)
    {
        var start = text.IndexOf(Marker);
        var end = start < 0 ? -1 : text.IndexOf(Marker, start + 1);
        if (start < 0 || end < 0)
        {
            return text;
        }

        var rest = text.Remove(start, end - start + 1);
        return rest.Trim('\n', '\r', ' ');
    }

    private static string DescribeTv(SeriesResult result)
    {
        var sb = new StringBuilder();
        var released = result.Movies.Count - result.Unreleased;
        var current = result.CurrentSeason is int cs ? result.Movies.FirstOrDefault(m => m.SeasonNumber == cs) : null;

        if (current is not null)
        {
            sb.Append(current.Title).Append(": ");
            sb.Append(current.Status switch
            {
                "owned" => "you have all " + current.EpisodesAired + " episodes.",
                "unreleased" => "not out yet.",
                _ => "you have " + current.EpisodesHave + " of " + current.EpisodesAired + " episodes."
            });
            if (result.MissingEpisodes.Count > 0)
            {
                sb.Append("\nMissing:");
                foreach (var ep in result.MissingEpisodes.Take(20))
                {
                    sb.Append("\n✗ ").Append(ep);
                }

                if (result.MissingEpisodes.Count > 20)
                {
                    sb.Append("\n…and ").Append(result.MissingEpisodes.Count - 20).Append(" more");
                }
            }

            sb.Append("\n\n");
        }

        sb.Append(result.Name).Append(": ").Append(result.Owned).Append(" of ").Append(released).Append(released == 1 ? " season complete" : " seasons complete");
        if (result.Partial > 0)
        {
            sb.Append(", ").Append(result.Partial).Append(" partial");
        }

        if (result.Missing > 0)
        {
            sb.Append(", ").Append(result.Missing).Append(" to buy");
        }

        sb.Append('.');
        foreach (var m in result.Movies)
        {
            var mark = m.Status switch { "owned" => "✓", "partial" => "◐", "unreleased" => "○", _ => "✗" };
            sb.Append('\n').Append(mark).Append(' ').Append(m.Title);
            if (m.Year is int y)
            {
                sb.Append(" (").Append(y).Append(')');
            }

            sb.Append(m.Status switch
            {
                "partial" => ": " + m.EpisodesHave + " of " + m.EpisodesAired + " episodes",
                "unreleased" => ": not out yet",
                _ => string.Empty
            });
            if (m.IsCurrent && current is null)
            {
                sb.Append(" ← this one");
            }
        }

        return sb.ToString();
    }

    private static JsonNode? Get(JsonObject obj, string name)
        => obj[name] ?? obj[char.ToLowerInvariant(name[0]) + name[1..]];

    internal static string? Describe(SeriesResult result)
    {
        var sb = new StringBuilder();
        var title = (SeriesEntry m) => m.Title + (m.Year is null ? string.Empty : " (" + m.Year.Value.ToString(CultureInfo.InvariantCulture) + ")");

        if (result.Kind == "tv")
        {
            return DescribeTv(result);
        }

        if (result.Kind == "person")
        {
            var need = result.Movies.Where(m => m.Status is "missing" or "digital").ToList();
            if (need.Count == 0)
            {
                return null;
            }

            sb.Append("Movies with ").Append(result.Name).Append(": you have ")
                .Append(result.Owned).Append(" of ").Append(result.Movies.Count - result.Unreleased).Append(" on disc, ")
                .Append(result.Missing).Append(" to buy");
            if (result.Digital > 0)
            {
                sb.Append(", ").Append(result.Digital).Append(" digital only");
            }

            sb.Append('.');
            foreach (var m in need.Take(MaxActorMovies))
            {
                sb.Append('\n').Append(m.Status == "digital" ? "◇ " : "✗ ").Append(title(m));
                if (m.Status == "digital")
                {
                    sb.Append(" (digital only)");
                }
            }

            if (need.Count > MaxActorMovies)
            {
                sb.Append("\n…and ").Append(need.Count - MaxActorMovies).Append(" more");
            }

            return sb.ToString();
        }

        if (result.Movies.Count < 2)
        {
            return null;
        }

        sb.Append(result.Name).Append(": ")
            .Append(result.Owned).Append(" of ").Append(result.Movies.Count - result.Unreleased).Append(" on disc");
        if (result.Digital > 0)
        {
            sb.Append(", ").Append(result.Digital).Append(" digital only");
        }

        if (result.Missing > 0)
        {
            sb.Append(", ").Append(result.Missing).Append(" to buy");
        }

        sb.Append('.');
        var showAll = result.Movies.Count <= ListAllUpTo;
        for (var i = 0; i < result.Movies.Count; i++)
        {
            var m = result.Movies[i];
            if (!showAll && m.Status == "owned" && !m.IsCurrent)
            {
                continue;
            }

            var mark = m.Status switch { "owned" => "✓", "digital" => "◇", "unreleased" => "○", _ => "✗" };
            sb.Append('\n').Append(mark).Append(' ').Append(i + 1).Append(". ").Append(title(m));
            if (m.Status == "digital")
            {
                sb.Append(" (digital only)");
            }
            else if (m.Status == "unreleased")
            {
                sb.Append(" (not out yet)");
            }

            if (m.IsCurrent)
            {
                sb.Append(" ← this one");
            }
        }

        if (!showAll)
        {
            sb.Append("\n(").Append(result.Owned).Append(" you own are not listed)");
        }

        return sb.ToString();
    }
}
