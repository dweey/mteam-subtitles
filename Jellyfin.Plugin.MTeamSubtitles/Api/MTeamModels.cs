using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.MTeamSubtitles.Api;

/// <summary>
/// Generic M-Team API response envelope.
/// </summary>
/// <typeparam name="T">Payload type.</typeparam>
public class MTeamApiResponse<T>
{
    [JsonPropertyName("code")]
    public string? Code { get; set; }

    [JsonPropertyName("message")]
    public string? Message { get; set; }

    [JsonPropertyName("data")]
    public T? Data { get; set; }

    public bool IsSuccess =>
        string.Equals(Code, "0", StringComparison.Ordinal)
        || string.Equals(Message, "SUCCESS", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Paginated response wrapper returned by M-Team search endpoints.
/// </summary>
/// <typeparam name="T">Item type.</typeparam>
public class MTeamPaginatedData<T>
{
    [JsonPropertyName("pageNumber")]
    public string? PageNumber { get; set; }

    [JsonPropertyName("pageSize")]
    public string? PageSize { get; set; }

    [JsonPropertyName("total")]
    public string? Total { get; set; }

    [JsonPropertyName("totalPages")]
    public string? TotalPages { get; set; }

    [JsonPropertyName("data")]
    public List<T> Data { get; set; } = [];
}

/// <summary>
/// Request payload for POST /api/subtitle/search.
/// </summary>
public class MTeamSubtitleSearchRequest
{
    [JsonPropertyName("keyword")]
    public string Keyword { get; set; } = string.Empty;

    [JsonPropertyName("pageNumber")]
    public int PageNumber { get; set; } = 1;

    [JsonPropertyName("pageSize")]
    public int PageSize { get; set; } = 20;
}

/// <summary>
/// Subtitle metadata item returned by M-Team API.
/// </summary>
public class MTeamSubtitleItem
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("filename")]
    public string Filename { get; set; } = string.Empty;

    [JsonPropertyName("torrent")]
    public string? Torrent { get; set; }

    [JsonPropertyName("size")]
    public string? Size { get; set; }

    [JsonPropertyName("lang")]
    public string? Lang { get; set; }

    [JsonPropertyName("ext")]
    public string? Ext { get; set; }

    [JsonPropertyName("hits")]
    public string? Hits { get; set; }

    [JsonPropertyName("anonymous")]
    public bool Anonymous { get; set; }

    [JsonPropertyName("author")]
    public string? Author { get; set; }

    [JsonPropertyName("createdDate")]
    public string? CreatedDate { get; set; }

    [JsonPropertyName("lastModifiedDate")]
    public string? LastModifiedDate { get; set; }
}

/// <summary>
/// Result of downloading a subtitle file from M-Team.
/// </summary>
public sealed class MTeamDownloadedSubtitle
{
    public required byte[] Content { get; init; }

    public string? FileName { get; init; }
}
