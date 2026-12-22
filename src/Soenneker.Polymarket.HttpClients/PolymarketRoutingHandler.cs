using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;

namespace Soenneker.Polymarket.HttpClients;

internal sealed class PolymarketRoutingHandler : DelegatingHandler
{
    private static readonly Dictionary<string, Uri> _defaults = new(7, StringComparer.OrdinalIgnoreCase)
    {
        ["bridge"] = new("https://bridge.polymarket.com"),
        ["data"] = new("https://data-api.polymarket.com"),
        ["perps"] = new("https://api.perpetuals.polymarket.com"),
        ["clob"] = new("https://clob.polymarket.com"),
        ["combos-rfq"] = new("https://combos-rfq-api.polymarket.com"),
        ["gamma"] = new("https://gamma-api.polymarket.com"),
        ["relayer"] = new("https://relayer-v2.polymarket.com")
    };

    private readonly Dictionary<string, Uri> _baseUrls;

    public PolymarketRoutingHandler(IConfiguration configuration)
    {
        Dictionary<string, Uri>? overrides = null;
        SetOverride(ref overrides, "bridge", configuration["Polymarket:BaseUrls:Bridge"]);
        SetOverride(ref overrides, "data", configuration["Polymarket:BaseUrls:Data"]);
        SetOverride(ref overrides, "perps", configuration["Polymarket:BaseUrls:Perps"]);
        SetOverride(ref overrides, "clob", configuration["Polymarket:BaseUrls:Clob"]);
        SetOverride(ref overrides, "combos-rfq", configuration["Polymarket:BaseUrls:CombosRfq"]);
        SetOverride(ref overrides, "gamma", configuration["Polymarket:BaseUrls:Gamma"]);
        SetOverride(ref overrides, "relayer", configuration["Polymarket:BaseUrls:Relayer"]);
        _baseUrls = overrides ?? _defaults;
    }

    private static void SetOverride(ref Dictionary<string, Uri>? overrides, string prefix, string? value)
    {
        if (value is null)
            return;

        // Only handlers with custom endpoints need a private routing table.
        overrides ??= new Dictionary<string, Uri>(_defaults, StringComparer.OrdinalIgnoreCase);
        overrides[prefix] = new Uri(value, UriKind.Absolute);
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Uri requestUri = request.RequestUri ?? throw new InvalidOperationException("The Polymarket request URI is missing.");
        string path = requestUri.AbsolutePath;
        int secondSlash = path.IndexOf('/', 1);
        ReadOnlySpan<char> prefix = secondSlash < 0 ? path.AsSpan(1) : path.AsSpan(1, secondSlash - 1);

        if (!_baseUrls.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(prefix, out Uri? baseUrl))
            throw new InvalidOperationException($"Unknown Polymarket API prefix '{prefix}'.");

        string routedPath = secondSlash < 0 ? "/" : path[secondSlash..];
        var routedUri = new UriBuilder(baseUrl)
        {
            Path = CombinePaths(baseUrl.AbsolutePath, routedPath),
            Query = requestUri.Query.TrimStart('?')
        };

        request.RequestUri = routedUri.Uri;
        return base.SendAsync(request, cancellationToken);
    }

    private static string CombinePaths(string basePath, string requestPath)
    {
        if (string.IsNullOrEmpty(basePath) || basePath == "/")
            return requestPath;

        return string.Concat(basePath.AsSpan().TrimEnd('/'), "/", requestPath.AsSpan().TrimStart('/'));
    }
}
