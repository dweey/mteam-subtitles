# Jellyfin M-Team Subtitles Plugin

A native Jellyfin 12.x (.NET 10) subtitle provider plugin that searches and downloads subtitles from **M-Team** directly inside Jellyfin.

## Features

- Native `ISubtitleProvider` integration (supports manual "Search Subtitles" and scheduled subtitle downloads).
- Supports both `https://api.m-team.cc/api` and `https://api.m-team.io/api`.
- Client-side language filtering and priority ordering for Simplified Chinese (`25`), Traditional Chinese (`28`), English (`6`), Japanese (`15`), Korean (`16`), and optional Other (`18`).
- Automatic extraction of `.ass` / `.srt` / `.ssa` / `.vtt` / `.sub` files when M-Team returns `.zip` archives.
- Built-in **Test Connection** button in the Jellyfin Dashboard settings page.
- Automated GitHub Actions build, Release packaging, and Jellyfin Plugin Repository `manifest.json` updates.

## Installation via Jellyfin Plugin Repository

1. Push this repository to GitHub (public repository) and trigger a release:
   - Push a tag like `v1.0.0` (`git tag v1.0.0 && git push origin v1.0.0`), **or**
   - Manually run the **Release Plugin & Update Repository Manifest** workflow in GitHub Actions.
2. In Jellyfin Dashboard, go to **Plugins → Repositories → + (Add)**:
   - **Repository Name**: `M-Team Subtitles`
   - **Repository URL**:
     ```text
     https://raw.githubusercontent.com/dweey/mteam-subtitles/main/manifest.json
     ```
3. Go to **Plugins → Catalog**, find **M-Team Subtitles**, install it, and restart Jellyfin.

## Configuration

1. Open **Dashboard → Plugins → M-Team Subtitles**.
2. Enter your **Access Token (`x-api-key`)** generated from M-Team Control Panel → Laboratory → Access Tokens.
3. Click **Test Connection** to verify connectivity, then click **Save**.
4. Open **Dashboard → Libraries**, edit your Movie / TV libraries, and enable **M-Team** under **Subtitle Downloaders**.

## Local Build & Test

Requires **.NET 10 SDK**:

```bash
dotnet build -c Release
dotnet test -c Release
```
