using System.Net.Http.Headers;
using Microsoft.AspNetCore.Http.Features;

var builder = WebApplication.CreateBuilder(args);
AddBackend("Auth", "http://localhost:5051");
AddBackend("Catalog", "http://localhost:5119");
AddBackend("Trips", "http://localhost:5074");

void AddBackend(string name, string fallback)
{
    builder.Services.AddHttpClient(name, client =>
    {
        client.BaseAddress = new Uri((builder.Configuration[$"Services:{name}"] ?? fallback).TrimEnd('/') + "/");
        client.Timeout = TimeSpan.FromSeconds(15);
    }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false
    });
}

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = context => context.Context.Response.Headers.CacheControl = "no-cache"
});
app.MapGet("/health/live", () => Results.Ok(new { service = "web", status = "live" }));
app.MapMethods("/api/{resource}/{**tail}", ["GET", "POST", "PUT", "DELETE"], Forward);
app.Run();

static async Task Forward(string resource, string? tail, HttpContext context, IHttpClientFactory clients, CancellationToken ct)
{
    var backend = resource.ToLowerInvariant() switch
    {
        "auth" => "Auth",
        "countriesapi" or "placesapi" or "place-suggestions" => "Catalog",
        "trips" or "reports" => "Trips",
        _ => null
    };
    if (backend is null)
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }

    var parts = (tail ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries);
    if (parts.Any(part => part is "." or ".."))
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        return;
    }
    var path = "api/" + Uri.EscapeDataString(resource) + string.Concat(parts.Select(part => "/" + Uri.EscapeDataString(part)));
    using var request = new HttpRequestMessage(new HttpMethod(context.Request.Method), path + context.Request.QueryString);
    if (AuthenticationHeaderValue.TryParse(context.Request.Headers.Authorization, out var authorization))
        request.Headers.Authorization = authorization;

    if (context.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody == true)
    {
        request.Content = new StreamContent(context.Request.Body);
        if (MediaTypeHeaderValue.TryParse(context.Request.ContentType, out var type))
            request.Content.Headers.ContentType = type;
    }

    try
    {
        using var response = await clients.CreateClient(backend).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if ((int)response.StatusCode >= 500)
        {
            context.Response.StatusCode = (int)response.StatusCode;
            context.Response.Headers.CacheControl = "no-store";
            await context.Response.WriteAsJsonAsync(new { detail = "Сервис временно недоступен. Попробуйте ещё раз." }, ct);
            return;
        }

        context.Response.StatusCode = (int)response.StatusCode;
        if (response.Headers.Location is { IsAbsoluteUri: false } location)
            context.Response.Headers.Location = location.ToString();
        foreach (var header in response.Content.Headers)
            if (header.Key is "Content-Type" or "Content-Disposition")
                context.Response.Headers[header.Key] = header.Value.ToArray();
        if (response.Headers.WwwAuthenticate.Count > 0)
            context.Response.Headers.WWWAuthenticate = response.Headers.WwwAuthenticate.Select(value => value.ToString()).ToArray();
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers.XContentTypeOptions = "nosniff";
        await response.Content.CopyToAsync(context.Response.Body, ct);
    }
    catch (Exception exception) when (!ct.IsCancellationRequested && !context.Response.HasStarted &&
        (exception is HttpRequestException or OperationCanceledException))
    {
        context.Response.Headers.Clear();
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        await context.Response.WriteAsJsonAsync(new { detail = "Сервис временно недоступен. Проверьте запуск приложения." }, ct);
    }
}
