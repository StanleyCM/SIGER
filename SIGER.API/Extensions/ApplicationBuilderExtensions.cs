using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
using SIGER.API.Middleware;

namespace SIGER.API.Extensions;

public static class ApplicationBuilderExtensions
{
    public static WebApplication UseSigerApi(this WebApplication app)
    {
        var proxyAddresses = app.Configuration.GetSection("ReverseProxy:KnownProxies").Get<string[]>() ?? [];
        if (proxyAddresses.Length > 0)
        {
            var forwarding = new ForwardedHeadersOptions
            {
                ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
                ForwardLimit = 1
            };
            forwarding.KnownProxies.Clear();
            forwarding.KnownIPNetworks.Clear();
            foreach (var address in proxyAddresses)
            {
                if (!IPAddress.TryParse(address, out var proxy) || proxy.Equals(IPAddress.Any) || proxy.Equals(IPAddress.IPv6Any))
                    throw new InvalidOperationException("ReverseProxy:KnownProxies must contain explicit IP addresses.");
                forwarding.KnownProxies.Add(proxy);
            }
            app.UseForwardedHeaders(forwarding);
        }

        if (app.Environment.IsProduction()) app.UseHsts();

        // Logging wraps exception handling so it records the final mapped status.
        app.UseMiddleware<RequestLoggingMiddleware>();
        app.UseMiddleware<ExceptionHandlingMiddleware>();
        app.UseStatusCodePages(async context =>
        {
            var http = context.HttpContext;
            await ApiProblems.WriteAsync(http, http.Response.StatusCode, "HTTP request failed.");
        });
        app.UseWhen(context => !IsLocalHealthCheck(context), branch => branch.UseHttpsRedirection());
        if (app.Environment.IsProduction())
        {
            app.Use(async (context, next) =>
            {
                if (context.Request.IsHttps || IsLocalHealthCheck(context))
                    await next(context);
                else
                    await ApiProblems.WriteAsync(context, StatusCodes.Status400BadRequest, "HTTPS is required.");
            });
        }
        app.UseRouting();
        app.UseCors("ConfiguredOrigins");
        app.UseRateLimiter();
        if (app.Environment.IsDevelopment())
        {
            app.MapOpenApi().AllowAnonymous();
            app.UseSwaggerUI(options =>
            {
                options.SwaggerEndpoint("/openapi/v1.json", "SIGER API v1");
                options.RoutePrefix = "swagger";
            });
        }
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGet("/healthz", () => Results.Ok()).AllowAnonymous();
        app.MapControllers();
        return app;
    }

    private static bool IsLocalHealthCheck(HttpContext context) => context.Request.Path == "/healthz" &&
        context.Connection.RemoteIpAddress is { } peer && IPAddress.IsLoopback(peer);
}
