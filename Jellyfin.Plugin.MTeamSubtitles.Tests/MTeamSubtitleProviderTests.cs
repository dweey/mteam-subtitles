using System.IO.Compression;
using System.Net;
using System.Text;
using Jellyfin.Plugin.MTeamSubtitles.Api;
using Jellyfin.Plugin.MTeamSubtitles.Configuration;
using Jellyfin.Plugin.MTeamSubtitles.Providers;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Controller.Subtitles;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Jellyfin.Plugin.MTeamSubtitles.Tests;

public sealed class SubtitleLanguageMapperTests
{
    [Theory]
    [InlineData("zh", true, new[] { "25", "28", "18" })]
    [InlineData("zho", false, new[] { "25", "28" })]
    [InlineData("zh-CN", false, new[] { "25", "28" })]
    [InlineData("en", true, new[] { "6", "18" })]
    [InlineData("jpn", false, new[] { "15" })]
    [InlineData("kor", false, new[] { "16" })]
    public void ToMTeamLangIds_MapsExpectedIds(string language, bool includeOther, string[] expected)
    {
        var actual = SubtitleLanguageMapper.ToMTeamLangIds(language, includeOther);
        Assert.Equal(expected.OrderBy(x => x), actual.OrderBy(x => x));
    }

    [Theory]
    [InlineData("25", "chi")]
    [InlineData("28", "chi")]
    [InlineData("6", "eng")]
    [InlineData("15", "jpn")]
    [InlineData("16", "kor")]
    [InlineData("18", "und")]
    public void ToThreeLetterIsoLanguage_MapsCorrectly(string mteamLang, string expected)
    {
        Assert.Equal(expected, SubtitleLanguageMapper.ToThreeLetterIsoLanguage(mteamLang));
    }
}

public sealed class SubtitleArchiveExtractorTests
{
    [Fact]
    public void Extract_RawAssFile_ReturnsSameBytesAndFormat()
    {
        var bytes = Encoding.UTF8.GetBytes("[Script Info]\nTitle: Test");
        var (stream, format) = SubtitleArchiveExtractor.Extract(bytes, "ass", "movie.ass");

        Assert.Equal("ass", format);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        Assert.Equal("[Script Info]\nTitle: Test", reader.ReadToEnd());
    }

    [Fact]
    public void Extract_ZipArchive_PrefersAssOverSrt()
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            var srtEntry = zip.CreateEntry("movie.srt");
            using (var w = new StreamWriter(srtEntry.Open()))
            {
                w.Write("1\n00:00:01,000 --> 00:00:02,000\nHello");
            }

            var assEntry = zip.CreateEntry("movie.chs.ass");
            using (var w = new StreamWriter(assEntry.Open()))
            {
                w.Write("[Script Info]\nTitle: Extracted ASS");
            }
        }

        var (stream, format) = SubtitleArchiveExtractor.Extract(ms.ToArray(), "zip", "subtitles.zip");

        Assert.Equal("ass", format);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        Assert.Contains("Extracted ASS", reader.ReadToEnd());
    }
}

public sealed class MTeamSubtitleProviderTests
{
    [Fact]
    public void BuildSearchKeywords_ForEpisode_IncludesSeriesSeasonEpisode()
    {
        var req = new SubtitleSearchRequest
        {
            ContentType = VideoContentType.Episode,
            SeriesName = "Breaking Bad",
            ParentIndexNumber = 1,
            IndexNumber = 2,
            Name = "Cat's in the Bag...",
            MediaPath = "/tv/Breaking.Bad.S01E02.1080p.mkv"
        };

        var keywords = MTeamSubtitleProvider.BuildSearchKeywords(req);

        Assert.Equal("Breaking Bad S01E02", keywords[0]);
        Assert.Contains("Breaking Bad", keywords);
        Assert.Contains("Breaking.Bad.S01E02.1080p", keywords);
    }

    [Fact]
    public async Task SearchAndDownload_WithMockHttp_WorksEndToEnd()
    {
        var handler = new FakeMTeamHttpMessageHandler();
        using var httpClient = new HttpClient(handler);
        var apiClient = new MTeamApiClient(httpClient, NullLogger<MTeamApiClient>.Instance);
        var config = new PluginConfiguration
        {
            ApiBaseUrl = "https://api.m-team.cc/api",
            ApiKey = "test-api-key",
            PageSize = 10,
            IncludeOtherLanguage = false
        };

        var provider = new MTeamSubtitleProvider(
            apiClient,
            NullLogger<MTeamSubtitleProvider>.Instance,
            () => config);

        var searchResults = (await provider.Search(
            new SubtitleSearchRequest
            {
                ContentType = VideoContentType.Movie,
                Name = "The Matrix",
                TwoLetterISOLanguageName = "zh"
            },
            CancellationToken.None)).ToList();

        // Only lang=25 should remain (lang=6 English is filtered out).
        var sub = Assert.Single(searchResults);
        Assert.Equal("M-Team", sub.ProviderName);
        Assert.Equal("ass", sub.Format);
        Assert.Equal("chi", sub.ThreeLetterISOLanguageName);
        Assert.Equal(299, sub.DownloadCount);

        var download = await provider.GetSubtitles(sub.Id, CancellationToken.None);
        Assert.Equal("ass", download.Format);
        Assert.Equal("chi", download.Language);

        using var reader = new StreamReader(download.Stream, Encoding.UTF8);
        var content = await reader.ReadToEndAsync();
        Assert.Contains("[Script Info]", content);
    }

    private sealed class FakeMTeamHttpMessageHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri?.PathAndQuery ?? string.Empty;

            if (path.EndsWith("/subtitle/search", StringComparison.Ordinal))
            {
                Assert.True(request.Headers.Contains("x-api-key"));
                Assert.True(request.Headers.Contains("User-Agent"));

                const string searchJson = """
                {
                  "code": "0",
                  "message": "SUCCESS",
                  "data": {
                    "pageNumber": "1",
                    "pageSize": "10",
                    "total": "2",
                    "totalPages": "1",
                    "data": [
                      {
                        "id": "59725",
                        "name": "The Matrix chs",
                        "filename": "The.Matrix.1999.chs.ass",
                        "torrent": "1098526",
                        "size": "151106",
                        "lang": "25",
                        "ext": "ass",
                        "hits": "299",
                        "anonymous": true,
                        "createdDate": "2025-12-23 17:25:55"
                      },
                      {
                        "id": "47559",
                        "name": "The Matrix eng",
                        "filename": "The.Matrix.1999.eng.srt",
                        "torrent": "533504",
                        "size": "98229",
                        "lang": "6",
                        "ext": "srt",
                        "hits": "146",
                        "anonymous": true,
                        "createdDate": "2021-12-29 20:52:51"
                      }
                    ]
                  }
                }
                """;

                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(searchJson, Encoding.UTF8, "application/json")
                });
            }

            if (path.EndsWith("/subtitle/genlink", StringComparison.Ordinal))
            {
                const string genlinkJson = """
                {
                  "code": "0",
                  "message": "SUCCESS",
                  "data": "fake_credential_token%3D"
                }
                """;

                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(genlinkJson, Encoding.UTF8, "application/json")
                });
            }

            if (path.Contains("/subtitle/dlV2?credential=fake_credential_token%3D", StringComparison.Ordinal))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(Encoding.UTF8.GetBytes("[Script Info]\nTitle: Matrix"))
                });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }
}
