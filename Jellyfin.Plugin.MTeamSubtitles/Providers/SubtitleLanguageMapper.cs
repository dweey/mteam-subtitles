namespace Jellyfin.Plugin.MTeamSubtitles.Providers;

/// <summary>
/// Maps between Jellyfin ISO language codes and M-Team numeric language IDs.
/// Verified against POST /api/system/langs on M-Team.
/// </summary>
public static class SubtitleLanguageMapper
{
    public const string SimplifiedChineseId = "25";
    public const string TraditionalChineseId = "28";
    public const string EnglishId = "6";
    public const string JapaneseId = "15";
    public const string KoreanId = "16";
    public const string OtherId = "18";

    /// <summary>
    /// Converts a Jellyfin requested language code (ISO 639-1, ISO 639-2, or BCP-47)
    /// into the matching M-Team language IDs.
    /// Returns an empty set when no specific mapping exists (meaning no filtering).
    /// </summary>
    public static IReadOnlySet<string> ToMTeamLangIds(string? jellyfinLanguage, bool includeOther)
    {
        if (string.IsNullOrWhiteSpace(jellyfinLanguage))
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }

        var normalized = jellyfinLanguage.Trim().ToLowerInvariant().Replace('_', '-');
        var ids = new HashSet<string>(StringComparer.Ordinal);

        if (normalized is "zh-cn" or "zh-hans" or "zh-sg" or "chs")
        {
            ids.Add(SimplifiedChineseId);
            ids.Add(TraditionalChineseId);
        }
        else if (normalized is "zh-tw" or "zh-hant" or "zh-hk" or "zh-mo" or "cht")
        {
            ids.Add(TraditionalChineseId);
            ids.Add(SimplifiedChineseId);
        }
        else if (normalized is "zh" or "zho" or "chi" || normalized.StartsWith("zh-", StringComparison.Ordinal))
        {
            ids.Add(SimplifiedChineseId);
            ids.Add(TraditionalChineseId);
        }
        else if (normalized is "en" or "eng" || normalized.StartsWith("en-", StringComparison.Ordinal))
        {
            ids.Add(EnglishId);
        }
        else if (normalized is "ja" or "jpn" || normalized.StartsWith("ja-", StringComparison.Ordinal))
        {
            ids.Add(JapaneseId);
        }
        else if (normalized is "ko" or "kor" || normalized.StartsWith("ko-", StringComparison.Ordinal))
        {
            ids.Add(KoreanId);
        }

        if (ids.Count > 0 && includeOther)
        {
            ids.Add(OtherId);
        }

        return ids;
    }

    /// <summary>
    /// Converts an M-Team numeric language ID into a Jellyfin ISO 639-2 three-letter language code.
    /// </summary>
    public static string ToThreeLetterIsoLanguage(string? mteamLangId, string? fallbackLanguage = null)
    {
        return mteamLangId?.Trim() switch
        {
            SimplifiedChineseId => "chi",
            TraditionalChineseId => "chi",
            EnglishId => "eng",
            JapaneseId => "jpn",
            KoreanId => "kor",
            _ => string.IsNullOrWhiteSpace(fallbackLanguage) ? "und" : fallbackLanguage.Trim()
        };
    }

    /// <summary>
    /// Gets a human-readable label for an M-Team language ID.
    /// </summary>
    public static string GetDisplayLabel(string? mteamLangId)
    {
        return mteamLangId?.Trim() switch
        {
            SimplifiedChineseId => "简体中文",
            TraditionalChineseId => "繁體中文",
            EnglishId => "English",
            JapaneseId => "日本語",
            KoreanId => "한국어",
            OtherId => "Other",
            _ => $"Lang#{mteamLangId}"
        };
    }

    /// <summary>
    /// Returns a sorting priority score (lower is better) for an M-Team language ID
    /// given the requested Jellyfin language.
    /// </summary>
    public static int GetLanguageMatchPriority(string? mteamLangId, string? requestedLanguage)
    {
        var normalized = requestedLanguage?.Trim().ToLowerInvariant().Replace('_', '-') ?? string.Empty;
        var langId = mteamLangId?.Trim() ?? string.Empty;

        if (normalized is "zh-tw" or "zh-hant" or "zh-hk" or "zh-mo" or "cht")
        {
            return langId switch
            {
                TraditionalChineseId => 0,
                SimplifiedChineseId => 1,
                OtherId => 2,
                _ => 3
            };
        }

        if (normalized is "zh" or "zho" or "chi" || normalized.StartsWith("zh-", StringComparison.Ordinal))
        {
            return langId switch
            {
                SimplifiedChineseId => 0,
                TraditionalChineseId => 1,
                OtherId => 2,
                _ => 3
            };
        }

        return langId == OtherId ? 2 : 0;
    }
}
