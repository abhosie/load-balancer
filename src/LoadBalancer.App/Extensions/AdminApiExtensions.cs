using System.Net;
using LoadBalancer.Core.Models;
using LoadBalancer.Core.Interfaces;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting;

namespace LoadBalancer.App.Extensions;

internal static class AdminApiExtensions
{
    /// <summary>
    /// Configure the in-process admin Kestrel server (HTTP only: listen address/port).
    /// </summary>
    public static void ConfigureAdminKestrel(this WebApplicationBuilder builder, LoadBalancerConfig cfg)
    {
        builder.WebHost.UseKestrel(opts =>
        {
            var ip = (IPAddress.TryParse(cfg.AdminListenAddress, out var parsed) && parsed != null)
                ? parsed
                : IPAddress.Loopback;
            opts.Listen(ip, cfg.AdminPort);
        });
    }

    /// <summary>
    /// Adds minimal header-based auth and feature toggles for the admin API.
    /// - 404s all requests when AdminEnabled is false
    /// - 401 when X-Api-Key header is required and missing/invalid
    /// </summary>
    public static void UseAdminAuth(this WebApplication app, LoadBalancerConfig cfg)
    {
        app.Use(async (ctx, next) =>
        {
            if (!cfg.AdminEnabled)
            {
                ctx.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }
            if (!string.IsNullOrEmpty(cfg.AdminApiKey))
            {
                if (!ctx.Request.Headers.TryGetValue("X-Api-Key", out var val) || val != cfg.AdminApiKey)
                {
                    ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return;
                }
            }
            await next();
        });
    }

    /// <summary>
    /// Maps admin routes under an optional base path:
    /// - GET  {base}/backends                  -> list backend snapshots (endpoint: address/host/port, state, active, lastCheck)
    /// - POST {base}/backends/{address}/remove -> mark as Draining (later -> Removed)
    /// - POST {base}/backends/{address}/add    -> re-add existing Removed (set Down; health promotes). Unknown addresses are ignored.
    /// </summary>
    public static void MapAdminApi(this WebApplication app, IBackendAdmin admin, LoadBalancerConfig cfg)
    {
        var basePath = cfg.AdminBasePath?.TrimEnd('/') ?? string.Empty;
        // Reserve the base path and 404 any unknown subpaths
        if (!string.IsNullOrEmpty(basePath)) app.Map($"{basePath}/{{**catchall}}", _ => Results.NotFound());

        app.MapGet($"{basePath}/backends", () => Results.Json(admin.Backends));
        app.MapPost($"{basePath}/backends/{{address}}/remove", (string address) => { admin.RemoveFromRotation(address); return Results.Ok(); });
        app.MapPost($"{basePath}/backends/{{address}}/add", (string address) =>
        {
            // Ensure present and let health checks set Up/Down
            admin.AddToRotation(address);
            return Results.Ok();
        });
    }
}
