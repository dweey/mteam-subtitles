using System.Net.Mime;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.MTeamSubtitles.Api;

/// <summary>
/// Request payload for testing M-Team API connectivity from the plugin settings page.
/// </summary>
public sealed class TestConnectionRequest
{
    public string? ApiBaseUrl { get; set; }

    public string? ApiKey { get; set; }

    public string? UserAgent { get; set; }

    public int RequestTimeoutSeconds { get; set; } = 30;
}

/// <summary>
/// Response payload for connection tests.
/// </summary>
public sealed class TestConnectionResponse
{
    public bool Success { get; set; }

    public string Message { get; set; } = string.Empty;
}

/// <summary>
/// Admin-only controller used by the plugin configuration UI to test M-Team API settings.
/// </summary>
[ApiController]
[Route("MTeamSubtitles")]
[Authorize(Policy = "RequiresElevation")]
[Produces(MediaTypeNames.Application.Json)]
public sealed class MTeamTestController : ControllerBase
{
    private readonly IMTeamApiClient _apiClient;

    public MTeamTestController(IMTeamApiClient apiClient)
    {
        _apiClient = apiClient;
    }

    [HttpPost("TestConnection")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<TestConnectionResponse>> TestConnection(
        [FromBody] TestConnectionRequest request,
        CancellationToken cancellationToken)
    {
        var baseUrl = string.IsNullOrWhiteSpace(request.ApiBaseUrl)
            ? "https://api.m-team.cc/api"
            : request.ApiBaseUrl;

        var userAgent = string.IsNullOrWhiteSpace(request.UserAgent)
            ? "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36"
            : request.UserAgent;

        var (success, message) = await _apiClient.TestConnectionAsync(
            baseUrl,
            request.ApiKey ?? string.Empty,
            userAgent,
            request.RequestTimeoutSeconds,
            cancellationToken).ConfigureAwait(false);

        return Ok(new TestConnectionResponse
        {
            Success = success,
            Message = message
        });
    }
}
