using System.Text;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Jellyfin.Plugin.SeriesChecklist.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.SeriesChecklist.Web;

/// <summary>Registers the plugin's services and the middleware that adds its script to the web client.</summary>
public class ServiceRegistrator : IPluginServiceRegistrator
{
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<TmdbClient>();
        serviceCollection.AddSingleton<ChecklistService>();
        serviceCollection.AddSingleton<MissingService>();
        serviceCollection.AddTransient<IStartupFilter, IndexInjectionStartupFilter>();
    }
}

public class IndexInjectionStartupFilter : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
        => app =>
        {
            app.UseMiddleware<IndexInjectionMiddleware>();
            app.UseMiddleware<DescriptionInjectionMiddleware>();
            next(app);
        };
}

/// <summary>
/// Rewrites the web client's index.html on the way out so it loads checklist.js.
/// Nothing on disk is changed, so Jellyfin upgrades and uninstalling the plugin leave no trace.
/// </summary>
public class IndexInjectionMiddleware
{
    private const string Marker = "SeriesChecklist/checklist.js";
    private readonly RequestDelegate _next;

    public IndexInjectionMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path.Value ?? string.Empty;
        var isIndex = HttpMethods.IsGet(context.Request.Method)
            && (path.EndsWith("/web/", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith("/web/index.html", StringComparison.OrdinalIgnoreCase));
        if (!isIndex || Plugin.Instance?.Configuration.ShowOnMoviePages == false)
        {
            await _next(context).ConfigureAwait(false);
            return;
        }

        // Ask for the plain, full file so it can be edited.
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

        buffer.Position = 0;
        var isHtml = context.Response.StatusCode == StatusCodes.Status200OK
            && (context.Response.ContentType?.StartsWith("text/html", StringComparison.OrdinalIgnoreCase) ?? false);
        if (!isHtml)
        {
            await buffer.CopyToAsync(original).ConfigureAwait(false);
            return;
        }

        var html = Encoding.UTF8.GetString(buffer.ToArray());
        if (!html.Contains(Marker, StringComparison.Ordinal))
        {
            // Relative to /web/, so it works behind a base URL or a reverse proxy path.
            const string Tag = "<script defer src=\"../SeriesChecklist/checklist.js\"></script>";
            var at = html.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
            html = at >= 0 ? html.Insert(at, Tag) : html + Tag;
        }

        var bytes = Encoding.UTF8.GetBytes(html);
        context.Response.Headers.Remove("ETag");
        context.Response.Headers.Remove("Last-Modified");
        context.Response.Headers.CacheControl = "no-cache";
        context.Response.ContentLength = bytes.Length;
        await original.WriteAsync(bytes).ConfigureAwait(false);
    }
}
