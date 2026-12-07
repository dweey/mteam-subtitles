using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.MTeamSubtitles.Api;

/// <summary>
/// Contract for calling M-Team subtitle APIs.
/// </summary>
public interface IMTeamApiClient
{
    Task<IReadOnlyList<MTeamSubtitleItem>> SearchSubtitlesAsync(
        string baseUrl,
        string apiKey,
        string userAgent,
        string keyword,
        int pageNumber,
        int pageSize,
        int timeoutSeconds,
        CancellationToken cancellationToken);

    Task<string> GenerateDownloadCredentialAsync(
        string baseUrl,
        string apiKey,
        string userAgent,
        string subtitleId,
        int timeoutSeconds,
        CancellationToken cancellationToken);

    Task<MTeamDownloadedSubtitle> DownloadSubtitleAsync(
        string baseUrl,
        string userAgent,
        string credential,
        int timeoutSeconds,
        CancellationToken cancellationToken);

    Task<(bool Success, string Message)> TestConnectionAsync(
        string baseUrl,
        string apiKey,
        string userAgent,
        int timeoutSeconds,
        CancellationToken cancellationToken);
}

/// <summary>
/// HTTP client wrapper for M-Team subtitle API endpoints.
/// </summary>
public sealed class MTeamApiClient : IMTeamApiClient
{
    public const string HttpClientName = "MTeamSubtitles";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly IHttpClientFactory? _httpClientFactory;
    private readonly HttpClient? _directHttpClient;
    private readonly ILogger<MTeamApiClient> _logger;

    public MTeamApiClient(IHttpClientFactory httpClientFactory, ILogger<MTeamApiClient> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    internal MTeamApiClient(HttpClient httpClient, ILogger<MTeamApiClient> logger)
    {
        _directHttpClient = httpClient;
        _logger = logger;
    }

    private HttpClient GetHttpClient()
    {
        return _httpClientFactory is not null
            ? _httpClientFactory.CreateClient(HttpClientName)
            : _directHttpClient!;
    }

    public async Task<IReadOnlyList<MTeamSubtitleItem>> SearchSubtitlesAsync(
        string baseUrl,
        string apiKey,
        string userAgent,
        string keyword,
        int pageNumber,
        int pageSize,
        int timeoutSeconds,
        CancellationToken cancellationToken)
    {
        var normalizedBase = NormalizeBaseUrl(baseUrl);
        var url = $"{normalizedBase}/subtitle/search";

        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(new MTeamSubtitleSearchRequest
            {
                Keyword = keyword,
                PageNumber = Math.Max(1, pageNumber),
                PageSize = Math.Clamp(pageSize, 1, 100)
            })
        };

        ApplyHeaders(request, apiKey, userAgent);

        using var cts = CreateTimeoutCts(timeoutSeconds, cancellationToken);
        using var response = await GetHttpClient().SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var payload = await response.Content.ReadFromJsonAsync<MTeamApiResponse<MTeamPaginatedData<MTeamSubtitleItem>>>(JsonOptions, cts.Token).ConfigureAwait(false);
        if (payload is null)
        {
            throw new InvalidOperationException("M-Team subtitle search returned an empty response.");
        }

        if (!payload.IsSuccess)
        {
            throw new InvalidOperationException($"M-Team subtitle search failed (code={payload.Code}): {payload.Message}");
        }

        return payload.Data?.Data ?? [];
    }

    public async Task<string> GenerateDownloadCredentialAsync(
        string baseUrl,
        string apiKey,
        string userAgent,
        string subtitleId,
        int timeoutSeconds,
        CancellationToken cancellationToken)
    {
        var normalizedBase = NormalizeBaseUrl(baseUrl);
        var url = $"{normalizedBase}/subtitle/genlink";

        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new FormUrlEncodedContent(
            [
                new KeyValuePair<string, string>("id", subtitleId)
            ])
        };

        ApplyHeaders(request, apiKey, userAgent);

        using var cts = CreateTimeoutCts(timeoutSeconds, cancellationToken);
        using var response = await GetHttpClient().SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var payload = await response.Content.ReadFromJsonAsync<MTeamApiResponse<string>>(JsonOptions, cts.Token).ConfigureAwait(false);
        if (payload is null || !payload.IsSuccess || string.IsNullOrWhiteSpace(payload.Data))
        {
            throw new InvalidOperationException(
                $"M-Team genlink failed for subtitle {subtitleId} (code={payload?.Code}): {payload?.Message ?? "empty credential"}");
        }

        return payload.Data;
    }

    public async Task<MTeamDownloadedSubtitle> DownloadSubtitleAsync(
        string baseUrl,
        string userAgent,
        string credential,
        int timeoutSeconds,
        CancellationToken cancellationToken)
    {
        var normalizedBase = NormalizeBaseUrl(baseUrl);
        // Credential returned by genlink may already be URL-encoded (e.g. ending with %3D).
        var url = $"{normalizedBase}/subtitle/dlV2?credential={credential}";

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        ApplyHeaders(request, apiKey: null, userAgent: userAgent);

        using var cts = CreateTimeoutCts(timeoutSeconds, cancellationToken);
        using var response = await GetHttpClient().SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var content = await response.Content.ReadAsByteArrayAsync(cts.Token).ConfigureAwait(false);
        var fileName = ExtractFileName(response.Content.Headers.ContentDisposition);

        return new MTeamDownloadedSubtitle
        {
            Content = content,
            FileName = fileName
        };
    }

    public async Task<(bool Success, string Message)> TestConnectionAsync(
        string baseUrl,
        string apiKey,
        string userAgent,
        int timeoutSeconds,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return (false, "API Key cannot be empty.");
        }

        try
        {
            var results = await SearchSubtitlesAsync(
                baseUrl,
                apiKey,
                userAgent,
                keyword: "Matrix",
                pageNumber: 1,
                pageSize: 1,
                timeoutSeconds: timeoutSeconds,
                cancellationToken: cancellationToken).ConfigureAwait(false);

            return (true, $"Connection succeeded. Sample query returned {results.Count} item(s).");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "M-Team connection test failed.");
            return (false, $"Connection failed: {ex.Message}");
        }
    }

    private static string NormalizeBaseUrl(string baseUrl)
    {
        var trimmed = string.IsNullOrWhiteSpace(baseUrl)
            ? "https://api.m-team.cc/api"
            : baseUrl.Trim().TrimEnd('/');

        return trimmed;
    }

    private static void ApplyHeaders(HttpRequestMessage request, string? apiKey, string userAgent)
    {
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            request.Headers.TryAddWithoutValidation("x-api-key", apiKey.Trim());
        }

        var ua = string.IsNullOrWhiteSpace(userAgent)
            ? "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36"
            : userAgent.Trim();

        request.Headers.TryAddWithoutValidation("User-Agent", ua);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("*/*"));
    }

    private static CancellationTokenSource CreateTimeoutCts(int timeoutSeconds, CancellationToken outerToken)
    {
        var cts = CancellationTokenSource.CreateLinkedTokenSource(outerToken);
        cts.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(timeoutSeconds, 5, 120)));
        return cts;
    }

    private static string? ExtractFileName(ContentDispositionHeaderValue? contentDisposition)
    {
        if (contentDisposition is null)
        {
            return null;
        }

        var raw = contentDisposition.FileNameStar ?? contentDisposition.FileName;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var unquoted = raw.Trim().Trim('"');
        try
        {
            return Uri.UnescapeDataString(unquoted);
        }
        catch
        {
            return unquoted;
        }
    }
}
