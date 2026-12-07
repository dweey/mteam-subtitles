using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.MTeamSubtitles.Configuration;

/// <summary>
/// Configuration for the M-Team Subtitles plugin.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// Gets or sets the M-Team API base URL (e.g. https://api.m-team.cc/api or https://api.m-team.io/api).
    /// </summary>
    public string ApiBaseUrl { get; set; } = "https://api.m-team.cc/api";

    /// <summary>
    /// Gets or sets the M-Team API access token (x-api-key).
    /// </summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the User-Agent header sent to M-Team API.
    /// M-Team redirects default CLI/bot user agents, so a browser-like UA is used by default.
    /// </summary>
    public string UserAgent { get; set; } = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    /// <summary>
    /// Gets or sets the number of subtitle results requested per search (1-100).
    /// </summary>
    public int PageSize { get; set; } = 20;

    /// <summary>
    /// Gets or sets a value indicating whether to include M-Team subtitles tagged as "Other" (lang=18)
    /// when filtering by requested language.
    /// </summary>
    public bool IncludeOtherLanguage { get; set; } = true;

    /// <summary>
    /// Gets or sets the HTTP request timeout in seconds.
    /// </summary>
    public int RequestTimeoutSeconds { get; set; } = 30;
}
