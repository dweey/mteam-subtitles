using System.IO.Compression;

namespace Jellyfin.Plugin.MTeamSubtitles.Providers;

/// <summary>
/// Extracts a usable subtitle stream and format from raw subtitle bytes or ZIP archives.
/// </summary>
public static class SubtitleArchiveExtractor
{
    private static readonly string[] PreferredExtensions = [".ass", ".srt", ".ssa", ".vtt", ".sub"];

    /// <summary>
    /// Extracts a subtitle stream and format string (without leading dot, e.g. "ass", "srt").
    /// </summary>
    public static (Stream Stream, string Format) Extract(byte[] content, string? hintExtension, string? fileName)
    {
        var ext = NormalizeExtension(hintExtension);
        if (string.IsNullOrEmpty(ext) && !string.IsNullOrWhiteSpace(fileName))
        {
            ext = NormalizeExtension(Path.GetExtension(fileName));
        }

        if (ext == "zip" || IsZipMagicHeader(content))
        {
            var extracted = TryExtractFromZip(content);
            if (extracted is not null)
            {
                return extracted.Value;
            }
        }

        var finalFormat = string.IsNullOrEmpty(ext) || ext == "zip" ? "srt" : ext;
        return (new MemoryStream(content, writable: false), finalFormat);
    }

    private static (Stream Stream, string Format)? TryExtractFromZip(byte[] zipBytes)
    {
        try
        {
            using var archiveStream = new MemoryStream(zipBytes, writable: false);
            using var archive = new ZipArchive(archiveStream, ZipArchiveMode.Read, leaveOpen: false);

            var candidates = archive.Entries
                .Where(e => !string.IsNullOrEmpty(e.Name) && e.Length > 0)
                .Select(e => new
                {
                    Entry = e,
                    Ext = Path.GetExtension(e.Name).ToLowerInvariant()
                })
                .Where(x => PreferredExtensions.Contains(x.Ext))
                .OrderBy(x => Array.IndexOf(PreferredExtensions, x.Ext))
                .ThenByDescending(x => x.Entry.Length)
                .ToList();

            var best = candidates.FirstOrDefault();
            if (best is null)
            {
                return null;
            }

            var output = new MemoryStream();
            using (var entryStream = best.Entry.Open())
            {
                entryStream.CopyTo(output);
            }

            output.Position = 0;
            return (output, best.Ext.TrimStart('.'));
        }
        catch
        {
            return null;
        }
    }

    private static bool IsZipMagicHeader(byte[] bytes)
    {
        return bytes.Length >= 4
            && bytes[0] == 0x50
            && bytes[1] == 0x4B
            && bytes[2] == 0x03
            && bytes[3] == 0x04;
    }

    public static string NormalizeExtension(string? ext)
    {
        if (string.IsNullOrWhiteSpace(ext))
        {
            return string.Empty;
        }

        return ext.Trim().TrimStart('.').ToLowerInvariant();
    }
}
