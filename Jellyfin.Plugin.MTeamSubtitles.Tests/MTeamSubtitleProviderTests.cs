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

public sealed class SubtitleTitleCleanerTests
{
    [Theory]
    [InlineData("冰雪奇缘.h265", "冰雪奇缘")]
    [InlineData("剑雨 (2010) - 1080p", "剑雨")]
    [InlineData("小丑 (2019) - 2160p", "小丑")]
    [InlineData("2001太空漫游 (1968) - 1080p", "2001太空漫游")]
    [InlineData("2046 (2004)", "2046")]
    [InlineData("Robot.Dreams.2023.GBR.BluRay.1080p.10bit.DTS-HD.MA.5.1.x265-beAst", "Robot Dreams")]
    [InlineData("Howl's.Moving.Castle.2004.BluRay.1080p.10bit.4Audio.DTS-HD.MA.5.1.x265-beAst", "Howl's Moving Castle")]
    [InlineData("My.Neighbor.Totoro.1988.Repack.V2.CHN.BluRay.1080p.10bit.7Audio.DTS-HD.MA.2.0.x265-beAst", "My Neighbor Totoro")]
    [InlineData("Ponyo.on.the.Cliff.by.the.Sea.2008.PROPER.BluRay.1080p.10bit.4Audio.DTS-HD.MA.6.1.x265-beAst", "Ponyo on the Cliff by the Sea")]
    [InlineData("3体 - S01E01 - 第 1 集", "3体")]
    [InlineData("幕府将军 - S01E10 - 第 10 集", "幕府将军")]
    public void CleanTitle_StripsReleaseTagsAndPreservesLeadingYears(string raw, string expected)
    {
        Assert.Equal(expected, SubtitleTitleCleaner.CleanTitle(raw));
    }

    [Fact]
    public void ExtractSearchCandidates_SplitsBilingualChineseAndEnglishTitles()
    {
        var zootopia = SubtitleTitleCleaner.ExtractSearchCandidates(
            "疯狂动物城.Zootopia.2016.CHN.BluRay.1080p.x265.10bit.4Audio.MNHD-FRDS").ToList();
        Assert.Equal(["疯狂动物城", "Zootopia"], zootopia);

        var conan = SubtitleTitleCleaner.ExtractSearchCandidates(
            "名侦探柯南.贝克街的亡灵.Detective.Conan.The.Phantom.of.Baker.Street.BD.2002.3Audio.MiniSD-TLF").ToList();
        Assert.Equal(["名侦探柯南 贝克街的亡灵", "Detective Conan The Phantom of Baker Street"], conan);
    }

    [Theory]
    [InlineData("阿凡达 水之道", "阿凡达")]
    [InlineData("名侦探柯南 贝克街的亡灵", "名侦探柯南")]
    [InlineData("冰雪奇缘 2", "冰雪奇缘")]
    [InlineData("疯狂动物城 Zootopia", "疯狂动物城")]
    [InlineData("START-559 中文标题示例", "START-559")]
    [InlineData("MIKR-014 テストタイトル", "MIKR-014")]
    [InlineData("ABC-123 English Description Here", "ABC-123")]
    [InlineData("FC2-PPV-1234567 标题", "FC2-PPV-1234567")]
    [InlineData("The Matrix", "The Matrix")]
    public void CleanScrapedTitle_TakesFirstSegmentBeforeSpaceForCjkOrCodeTitles(string raw, string expected)
    {
        Assert.Equal(expected, SubtitleTitleCleaner.CleanScrapedTitle(raw));
    }

    [Theory]
    [InlineData("第 1 集", true)]
    [InlineData("第10集", true)]
    [InlineData("Episode 3", true)]
    [InlineData("Cat's in the Bag...", false)]
    public void IsGenericEpisodeName_DetectsGenericLabels(string name, bool expected)
    {
        Assert.Equal(expected, SubtitleTitleCleaner.IsGenericEpisodeName(name));
    }
}

public sealed class MTeamSubtitleProviderTests
{
    [Fact]
    public void BuildSearchKeywords_ForEpisode_IncludesSeriesSeasonEpisodeAndOriginalTitle()
    {
        var req = new SubtitleSearchRequest
        {
            ContentType = VideoContentType.Episode,
            SeriesName = "幕府将军",
            ParentIndexNumber = 1,
            IndexNumber = 2,
            Name = "第 2 集",
            MediaPath = "/data1/tv_mp/幕府将军 (2024)/Season 1/幕府将军 - S01E02 - 第 2 集.mkv"
        };

        var keywords = MTeamSubtitleProvider.BuildSearchKeywords(req, originalTitle: "Shōgun");

        Assert.Equal("幕府将军 S01E02", keywords[0]);
        Assert.Equal("Shōgun S01E02", keywords[1]);
        Assert.Contains("幕府将军", keywords);
        Assert.Contains("Shōgun", keywords);
        Assert.DoesNotContain("第 2 集", keywords);
    }

    [Fact]
    public void BuildSearchKeywords_ForCodePrefixedMovie_OnlyReturnsCode()
    {
        var req = new SubtitleSearchRequest
        {
            ContentType = VideoContentType.Movie,
            Name = "SSNI-895 中文标题示例",
            MediaPath = "/data1/adult/SSNI-895/SSNI-895-U ltx.mp4"
        };

        var keywords = MTeamSubtitleProvider.BuildSearchKeywords(req, originalTitle: "夏はノーパンで過ごすタイトル");

        var only = Assert.Single(keywords);
        Assert.Equal("SSNI-895", only);
    }

    [Fact]
    public async Task Search_StopsAfterFirstKeywordWhenLanguageMatchedSubtitleFound()
    {
        var handler = new FakeMTeamHttpMessageHandler();
        using var httpClient = new HttpClient(handler);
        var apiClient = new MTeamApiClient(httpClient, NullLogger<MTeamApiClient>.Instance);
        var config = new PluginConfiguration
        {
            ApiBaseUrl = "https://api.m-team.cc/api",
            ApiKey = "test-api-key",
            PageSize = 20,
            IncludeOtherLanguage = false
        };

        var provider = new MTeamSubtitleProvider(
            apiClient,
            NullLogger<MTeamSubtitleProvider>.Instance,
            () => config);

        var results = (await provider.Search(
            new SubtitleSearchRequest
            {
                ContentType = VideoContentType.Movie,
                Name = "黑客帝国",
                MediaPath = "/data1/movie/The.Matrix.1999.1080p.mkv",
                TwoLetterISOLanguageName = "zh"
            },
            CancellationToken.None)).ToList();

        Assert.Single(results);
        Assert.Equal(1, handler.SearchCallCount);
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
        public int SearchCallCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri?.PathAndQuery ?? string.Empty;

            if (path.EndsWith("/subtitle/search", StringComparison.Ordinal))
            {
                SearchCallCount++;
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
