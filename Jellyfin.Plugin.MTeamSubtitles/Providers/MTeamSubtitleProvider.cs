using System.Globalization;
using Jellyfin.Plugin.MTeamSubtitles.Api;
using Jellyfin.Plugin.MTeamSubtitles.Configuration;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Controller.Subtitles;
using MediaBrowser.Model.Providers;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.MTeamSubtitles.Providers;

/// <summary>
/// Jellyfin subtitle provider backed by the M-Team subtitle API.
/// </summary>
public sealed class MTeamSubtitleProvider : ISubtitleProvider, IHasOrder
{
    private readonly IMTeamApiClient _apiClient;
    private readonly ILibraryManager? _libraryManager;
    private readonly ILogger<MTeamSubtitleProvider> _logger;
    private readonly Func<PluginConfiguration?> _configurationProvider;

    public MTeamSubtitleProvider(
        IMTeamApiClient apiClient,
        ILibraryManager libraryManager,
        ILogger<MTeamSubtitleProvider> logger)
        : this(apiClient, libraryManager, logger, () => Plugin.Instance?.Configuration)
    {
    }

    internal MTeamSubtitleProvider(
        IMTeamApiClient apiClient,
        ILogger<MTeamSubtitleProvider> logger,
        Func<PluginConfiguration?> configurationProvider,
        ILibraryManager? libraryManager = null)
    {
        _apiClient = apiClient;
        _libraryManager = libraryManager;
        _logger = logger;
        _configurationProvider = configurationProvider;
    }

    private MTeamSubtitleProvider(
        IMTeamApiClient apiClient,
        ILibraryManager? libraryManager,
        ILogger<MTeamSubtitleProvider> logger,
        Func<PluginConfiguration?> configurationProvider)
    {
        _apiClient = apiClient;
        _libraryManager = libraryManager;
        _logger = logger;
        _configurationProvider = configurationProvider;
    }

    /// <inheritdoc />
    public string Name => "M-Team";

    /// <inheritdoc />
    public IEnumerable<VideoContentType> SupportedMediaTypes =>
    [
        VideoContentType.Movie,
        VideoContentType.Episode
    ];

    /// <inheritdoc />
    public int Order => 3;

    /// <inheritdoc />
    public async Task<IEnumerable<RemoteSubtitleInfo>> Search(
        SubtitleSearchRequest request,
        CancellationToken cancellationToken)
    {
        var config = _configurationProvider();
        if (config is null || string.IsNullOrWhiteSpace(config.ApiKey))
        {
            _logger.LogDebug("M-Team Subtitles plugin is not configured (missing API key); skipping search.");
            return [];
        }

        var originalTitle = TryGetOriginalTitle(request);
        var keywords = BuildSearchKeywords(request, originalTitle);
        if (keywords.Count == 0)
        {
            _logger.LogDebug("No searchable title or filename available in SubtitleSearchRequest.");
            return [];
        }

        var requestedLang = !string.IsNullOrWhiteSpace(request.TwoLetterISOLanguageName)
            ? request.TwoLetterISOLanguageName
            : request.Language;

        var allowedLangIds = SubtitleLanguageMapper.ToMTeamLangIds(requestedLang, config.IncludeOtherLanguage);

        var foundById = new Dictionary<string, MTeamSubtitleItem>(StringComparer.Ordinal);
        foreach (var keyword in keywords)
        {
            try
            {
                _logger.LogInformation("Searching M-Team subtitles with keyword: {Keyword}", keyword);
                var items = await _apiClient.SearchSubtitlesAsync(
                    config.ApiBaseUrl,
                    config.ApiKey,
                    config.UserAgent,
                    keyword,
                    pageNumber: 1,
                    pageSize: config.PageSize,
                    timeoutSeconds: config.RequestTimeoutSeconds,
                    cancellationToken: cancellationToken).ConfigureAwait(false);

                foreach (var item in items)
                {
                    if (!string.IsNullOrWhiteSpace(item.Id))
                    {
                        foundById.TryAdd(item.Id, item);
                    }
                }

                // Stop immediately once we have at least one subtitle matching the requested language.
                var hasMatchingSubtitle = foundById.Values.Any(item =>
                    allowedLangIds.Count == 0
                    || (item.Lang is not null && allowedLangIds.Contains(item.Lang.Trim())));

                if (hasMatchingSubtitle)
                {
                    break;
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to search M-Team subtitles for keyword: {Keyword}", keyword);
            }
        }

        if (foundById.Count == 0)
        {
            return [];
        }

        var filtered = foundById.Values
            .Where(item => allowedLangIds.Count == 0 || (item.Lang is not null && allowedLangIds.Contains(item.Lang.Trim())))
            .OrderBy(item => SubtitleLanguageMapper.GetLanguageMatchPriority(item.Lang, requestedLang))
            .ThenByDescending(item => ParseIntSafe(item.Hits))
            .Select(item => MapToRemoteSubtitleInfo(item, requestedLang))
            .ToList();

        return filtered;
    }

    /// <inheritdoc />
    public async Task<SubtitleResponse> GetSubtitles(string id, CancellationToken cancellationToken)
    {
        var config = _configurationProvider();
        if (config is null || string.IsNullOrWhiteSpace(config.ApiKey))
        {
            throw new InvalidOperationException("M-Team Subtitles plugin is not configured (missing API key).");
        }

        var (subtitleId, ext, language) = ParseEncodedId(id);
        if (string.IsNullOrWhiteSpace(subtitleId))
        {
            throw new ArgumentException($"Invalid M-Team subtitle identifier: '{id}'.", nameof(id));
        }

        _logger.LogInformation("Downloading M-Team subtitle {SubtitleId} (ext={Ext})", subtitleId, ext);

        var credential = await _apiClient.GenerateDownloadCredentialAsync(
            config.ApiBaseUrl,
            config.ApiKey,
            config.UserAgent,
            subtitleId,
            config.RequestTimeoutSeconds,
            cancellationToken).ConfigureAwait(false);

        var downloaded = await _apiClient.DownloadSubtitleAsync(
            config.ApiBaseUrl,
            config.UserAgent,
            credential,
            config.RequestTimeoutSeconds,
            cancellationToken).ConfigureAwait(false);

        var (stream, format) = SubtitleArchiveExtractor.Extract(downloaded.Content, ext, downloaded.FileName);

        return new SubtitleResponse
        {
            Format = format,
            Language = language,
            Stream = stream
        };
    }

    /// <summary>
    /// Builds ordered, deduplicated search keywords from a Jellyfin <see cref="SubtitleSearchRequest"/>
    /// and an optional scraped original title (e.g. English title for a localized Chinese library item).
    /// </summary>
    internal static List<string> BuildSearchKeywords(SubtitleSearchRequest request, string? originalTitle = null)
    {
        var keywords = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddExact(string? value)
        {
            var trimmed = value?.Trim();
            if (!string.IsNullOrWhiteSpace(trimmed) && seen.Add(trimmed))
            {
                keywords.Add(trimmed);
            }
        }

        void AddCleanedCandidates(string? raw)
        {
            foreach (var candidate in SubtitleTitleCleaner.ExtractSearchCandidates(raw))
            {
                AddExact(candidate);
            }
        }

        if (request.ContentType == VideoContentType.Episode)
        {
            var seriesCandidates = new List<string>();
            var scrapedSeries = SubtitleTitleCleaner.CleanScrapedTitle(request.SeriesName);
            if (!string.IsNullOrWhiteSpace(scrapedSeries))
            {
                seriesCandidates.Add(scrapedSeries);
            }

            foreach (var c in SubtitleTitleCleaner.ExtractSearchCandidates(originalTitle))
            {
                if (!seriesCandidates.Contains(c, StringComparer.OrdinalIgnoreCase))
                {
                    seriesCandidates.Add(c);
                }
            }

            foreach (var series in seriesCandidates)
            {
                if (request.ParentIndexNumber.HasValue && request.IndexNumber.HasValue)
                {
                    AddExact($"{series} S{request.ParentIndexNumber.Value:D2}E{request.IndexNumber.Value:D2}");
                }
                else if (request.ParentIndexNumber.HasValue)
                {
                    AddExact($"{series} S{request.ParentIndexNumber.Value:D2}");
                }
            }

            foreach (var series in seriesCandidates)
            {
                AddExact(series);
            }

            if (!SubtitleTitleCleaner.IsGenericEpisodeName(request.Name))
            {
                AddExact(SubtitleTitleCleaner.CleanScrapedTitle(request.Name));
            }
        }
        else
        {
            var scrapedTitle = SubtitleTitleCleaner.CleanScrapedTitle(request.Name);
            AddExact(scrapedTitle);

            // For hyphenated code identifiers (e.g. "SSNI-895"), do not fall back to long
            // localized/original titles or suffixed filenames that won't match on M-Team.
            if (SubtitleTitleCleaner.IsCodeIdentifier(scrapedTitle))
            {
                return keywords;
            }

            AddCleanedCandidates(originalTitle);
        }

        if (!string.IsNullOrWhiteSpace(request.MediaPath))
        {
            var fileStem = Path.GetFileNameWithoutExtension(request.MediaPath);
            AddCleanedCandidates(fileStem);
        }

        return keywords;
    }

    private string? TryGetOriginalTitle(SubtitleSearchRequest request)
    {
        if (_libraryManager is null || string.IsNullOrWhiteSpace(request.MediaPath))
        {
            return null;
        }

        try
        {
            var item = _libraryManager.FindByPath(request.MediaPath, isFolder: false);
            if (item is Episode episode)
            {
                return episode.Series?.OriginalTitle;
            }

            return item?.OriginalTitle;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Could not resolve OriginalTitle for {MediaPath}", request.MediaPath);
            return null;
        }
    }

    internal static string EncodeSubtitleId(string subtitleId, string? ext, string? threeLetterLang)
    {
        var safeExt = SubtitleArchiveExtractor.NormalizeExtension(ext);
        var safeLang = string.IsNullOrWhiteSpace(threeLetterLang) ? "und" : threeLetterLang.Trim();
        return $"{subtitleId}|{safeExt}|{safeLang}";
    }

    internal static (string SubtitleId, string Ext, string Language) ParseEncodedId(string encodedId)
    {
        if (string.IsNullOrWhiteSpace(encodedId))
        {
            return (string.Empty, string.Empty, "und");
        }

        var parts = encodedId.Split('|');
        var subtitleId = parts[0].Trim();
        var ext = parts.Length > 1 ? parts[1].Trim() : string.Empty;
        var lang = parts.Length > 2 && !string.IsNullOrWhiteSpace(parts[2]) ? parts[2].Trim() : "und";
        return (subtitleId, ext, lang);
    }

    private RemoteSubtitleInfo MapToRemoteSubtitleInfo(MTeamSubtitleItem item, string? fallbackLanguage)
    {
        var threeLetterLang = SubtitleLanguageMapper.ToThreeLetterIsoLanguage(item.Lang, fallbackLanguage);
        var ext = SubtitleArchiveExtractor.NormalizeExtension(item.Ext);
        if (string.IsNullOrEmpty(ext) && !string.IsNullOrWhiteSpace(item.Filename))
        {
            ext = SubtitleArchiveExtractor.NormalizeExtension(Path.GetExtension(item.Filename));
        }

        var displayName = !string.IsNullOrWhiteSpace(item.Name)
            ? item.Name
            : item.Filename;

        var langLabel = SubtitleLanguageMapper.GetDisplayLabel(item.Lang);
        var commentParts = new List<string> { $"[{langLabel}]" };
        if (!string.IsNullOrWhiteSpace(item.Filename))
        {
            commentParts.Add(item.Filename);
        }

        if (!string.IsNullOrWhiteSpace(item.Size) && long.TryParse(item.Size, NumberStyles.Integer, CultureInfo.InvariantCulture, out var bytes))
        {
            commentParts.Add($"({bytes / 1024.0:F1} KB)");
        }

        return new RemoteSubtitleInfo
        {
            Id = EncodeSubtitleId(item.Id, ext, threeLetterLang),
            ProviderName = Name,
            Name = displayName,
            Format = string.IsNullOrEmpty(ext) ? "srt" : ext,
            ThreeLetterISOLanguageName = threeLetterLang,
            Author = item.Anonymous ? "Anonymous" : item.Author,
            Comment = string.Join(" ", commentParts),
            DownloadCount = ParseIntSafe(item.Hits),
            DateCreated = ParseDateSafe(item.CreatedDate)
        };
    }

    private static int? ParseIntSafe(string? value)
    {
        return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : null;
    }

    private static DateTime? ParseDateSafe(string? value)
    {
        return DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)
            ? parsed
            : null;
    }
}
