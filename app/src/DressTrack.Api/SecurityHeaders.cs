using Microsoft.Net.Http.Headers;

namespace DressTrack.Api;

public static class SecurityHeaders
{
    private const string NoSniff = "nosniff";
    private const string NoStore = "no-store";

    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            context.Response.OnStarting(() =>
            {
                var headers = context.Response.Headers;
                headers[HeaderNames.XContentTypeOptions] = NoSniff;
                headers[HeaderNames.CacheControl] = NoStore;
                return Task.CompletedTask;
            });
            await next();
        });
}
