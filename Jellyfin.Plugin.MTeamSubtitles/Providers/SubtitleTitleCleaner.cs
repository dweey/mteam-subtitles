using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.MTeamSubtitles.Providers;

/// <summary>
/// Cleans media titles and filenames by stripping release tags, codecs, resolutions,
/// trailing years, and splitting bilingual CJK+Latin titles for higher subtitle search hit rates.
/// </summary>
public static partial class SubtitleTitleCleaner
{
    // Matches trailing or parenthesized years like "(2019)" or "[2019]" anywhere after the start.
    [GeneratedRegex(@"(?<=.+?)[\(\[\（【]\s*(?:19|20)\d{2}(?:\s*-\s*(?:19|20)\d{2})?\s*[\)\]\）】].*$", RegexOptions.Compiled)]
    private static partial Regex BracketedYearTailRegex();

    // Matches bare years preceded by a separator (dot/space/underscore/dash) after at least 1 char,
    // so titles starting with a year like "2001太空漫游" or "2046" are preserved.
    [GeneratedRegex(@"(?<=[^\s._\-])[\s._\-]+(?:19|20)\d{2}(?:[\s._\-]|$).*$", RegexOptions.Compiled)]
    private static partial Regex BareYearTailRegex();

    // Matches common release/encoding/resolution/source/audio tags preceded by a separator.
    [GeneratedRegex(
        @"(?<=[^\s._\-])[\s._\-]+(?:2160p|1080p|720p|480p|4k|uhd|bluray|blu-ray|bdrip|bdremux|bd|d5|d9|dvdrip|web-dl|webrip|hdtv|remux|minisd|rerip|repack|proper|extended|unrated|imax|h\.?264|x264|h\.?265|x265|hevc|avc|av1|10bit|8bit|hdr10\+?|hdr|dovi|dv|dolby|atmos|dts(?:-hd)?|aac|ac3|flac|ddp?\d|multi-audio|\d+audio|chn|gbr|jpn|usa|v2)(?:[\s._\-]|$).*$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex ReleaseTagTailRegex();

    // Matches episode numbering suffix like "- S01E01 - 第 1 集" in filenames.
    [GeneratedRegex(@"(?<=.+?)[\s._\-]+S\d{1,2}E\d{1,3}(?:[\s._\-]|$).*$", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex EpisodeTailRegex();

    // Matches generic episode titles that should not be searched alone.
    [GeneratedRegex(@"^(?:第\s*\d+\s*[集话話]|Episode\s*\d+|EP?\s*\d+)$", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex GenericEpisodeNameRegex();

    // Splits leading CJK title + trailing English/Latin title (e.g. "疯狂动物城 Zootopia").
    [GeneratedRegex(@"^(?<cjk>[\p{IsCJKUnifiedIdeographs}\p{IsCJKCompatibilityIdeographs}\d\s：:·\-—《》！？!?]+?)\s+(?<latin>[A-Za-z][A-Za-z0-9\s':,\-!?&\.]+)$", RegexOptions.Compiled)]
    private static partial Regex BilingualCjkLatinRegex();

    // Matches any CJK ideograph or Japanese Kana.
    [GeneratedRegex(@"[\p{IsCJKUnifiedIdeographs}\p{IsCJKCompatibilityIdeographs}\p{IsHiragana}\p{IsKatakana}]", RegexOptions.Compiled)]
    private static partial Regex CjkCharRegex();

    // Matches leading alphanumeric code with hyphen (e.g. "START-559", "FC2-PPV-1234567").
    [GeneratedRegex(@"^[A-Za-z0-9]+-[A-Za-z0-9\-]+$", RegexOptions.Compiled)]
    private static partial Regex CodePrefixRegex();

    [GeneratedRegex(@"[\._]+", RegexOptions.Compiled)]
    private static partial Regex DotsAndUnderscoresRegex();

    [GeneratedRegex(@"\s{2,}", RegexOptions.Compiled)]
    private static partial Regex MultiWhitespaceRegex();

    /// <summary>
    /// Cleans a raw movie/series title or filename stem into a clean search title.
    /// </summary>
    public static string CleanTitle(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        var value = raw.Trim();

        value = EpisodeTailRegex().Replace(value, string.Empty);
        value = BracketedYearTailRegex().Replace(value, string.Empty);
        value = ReleaseTagTailRegex().Replace(value, string.Empty);
        value = BareYearTailRegex().Replace(value, string.Empty);

        value = DotsAndUnderscoresRegex().Replace(value, " ");
        value = value.Trim(' ', '-', '—', '_', '.', '[', ']', '(', ')');
        value = MultiWhitespaceRegex().Replace(value, " ");

        return value;
    }

    /// <summary>
    /// Expands a raw title into 1 or more clean search candidates (splitting bilingual CJK+Latin titles when detected).
    /// </summary>
    public static IEnumerable<string> ExtractSearchCandidates(string? raw)
    {
        var cleaned = CleanTitle(raw);
        if (string.IsNullOrWhiteSpace(cleaned))
        {
            yield break;
        }

        var bilingualMatch = BilingualCjkLatinRegex().Match(cleaned);
        if (bilingualMatch.Success)
        {
            var cjk = bilingualMatch.Groups["cjk"].Value.Trim(' ', '-', '—');
            var latin = bilingualMatch.Groups["latin"].Value.Trim(' ', '-', '—');

            if (cjk.Length >= 2)
            {
                yield return cjk;
            }

            if (latin.Length >= 2)
            {
                yield return latin;
            }

            yield break;
        }

        yield return cleaned;
    }

    /// <summary>
    /// Cleans a scraped Jellyfin title: if the cleaned title is separated by spaces and either
    /// contains CJK/Kana characters or starts with a hyphenated code (e.g. "START-559 ..."),
    /// keeps only the first segment before the first space.
    /// Pure English titles (e.g. "The Matrix") are kept intact so they are not truncated to "The".
    /// </summary>
    public static string CleanScrapedTitle(string? raw)
    {
        var cleaned = CleanTitle(raw);
        if (string.IsNullOrWhiteSpace(cleaned))
        {
            return string.Empty;
        }

        var spaceIndex = cleaned.IndexOf(' ');
        if (spaceIndex > 0)
        {
            var firstSegment = cleaned[..spaceIndex].Trim();
            if (CjkCharRegex().IsMatch(cleaned) || CodePrefixRegex().IsMatch(firstSegment))
            {
                return firstSegment;
            }
        }

        return cleaned;
    }

    /// <summary>
    /// Returns true if the cleaned value is a hyphenated code identifier (e.g. "SSNI-895", "START-559", "FC2-PPV-1234567").
    /// </summary>
    public static bool IsCodeIdentifier(string? value)
    {
        return !string.IsNullOrWhiteSpace(value) && CodePrefixRegex().IsMatch(value.Trim());
    }

    /// <summary>
    /// Returns true if an episode name is generic (e.g. "第 1 集", "Episode 1") and not useful as a standalone keyword.
    /// </summary>
    public static bool IsGenericEpisodeName(string? name)
    {
        return !string.IsNullOrWhiteSpace(name) && GenericEpisodeNameRegex().IsMatch(name.Trim());
    }
}
