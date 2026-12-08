<div align="center">

<h1><img src="docs/assets/nullglyph-banner.png" alt="NullGlyph. Icons, emoji, and stickers for Windows." width="1060"></h1>

[![Download for Windows](https://img.shields.io/badge/Download-Windows_x64-863BE3?style=for-the-badge)](https://github.com/iAmChump/NullGlyph/releases/latest)
[![Project website](https://img.shields.io/badge/Explore-NullGlyph-C895FF?style=for-the-badge)](https://iamchump.github.io/NullGlyph/)
[![MIT license](https://img.shields.io/badge/Code-MIT-332346?style=for-the-badge)](LICENSE)

<img src="docs/assets/picker-detail.jpg" alt="NullGlyph’s neon-purple picker with a Lucide icon selected and copy and export controls visible" width="385">

</div>

## What you can do

<table>
<tr>
<td width="50%" valign="top"><strong>Find and copy</strong><br>Search the local library by name or description. Copy SVG for design and code, or Unicode emoji for chat and documents.</td>
<td width="50%" valign="top"><strong>Export and organize</strong><br>Save SVG or PNG at the size you need, with embedded credits. Favorite glyphs and choose where exports go.</td>
</tr>
<tr>
<td valign="top"><strong>Choose your packs</strong><br>Install icons and logos, shared emoji for messaging apps, or Discord artwork and animated GIFs.</td>
<td valign="top"><strong>Keep it nearby</strong><br>Minimize to the notification area, use Ctrl+K to focus search, and install updates from the app when one is available.</td>
</tr>
</table>

## Install on Windows

1. Open the [latest release](https://github.com/iAmChump/NullGlyph/releases/latest) and download **NullGlyph-Setup-<version>.exe** under Assets.
2. Run setup. Keep the recommended packs or select the ones you want. You can also change the installation and export folders.
3. Open **NullGlyph** from the Start menu. To remove it later, use **Settings → Apps → Installed apps**.

<img src="docs/assets/installer.jpg" alt="NullGlyph Setup showing three optional packs and separate installation and export folders" width="860">

The installer includes the .NET desktop runtime and uses Microsoft Edge WebView2. The current installer is unsigned. The release's `latest.json` contains the installer’s SHA-256 digest for verification.

## Build and publish

Open `NullGlyph.slnx` with the .NET desktop development workload, or run `dotnet build NullGlyph.slnx` on Windows with the .NET 10 SDK. Run `installer\Build-Installer.cmd` to build the self-contained Windows x64 installer in `Releases`.

To publish a new version, bump `Version` in `NullGlyph.csproj`, commit the changes, and run `installer\Publish-Release.cmd`. The **Publish NullGlyph** Android Studio external tool runs the same command. GitHub Actions builds the tagged commit and publishes the installer and update manifest to this repository.

## Licenses and credits

NullGlyph’s code is [MIT-licensed](LICENSE). Bundled artwork and data retain their own [licenses and attributions](app/licenses). Brand marks can have separate usage terms. The installer preview uses cropped frames from Google’s Animated Noto Emoji, licensed under CC BY 4.0.

[Report an issue](https://github.com/iAmChump/NullGlyph/issues) · [Release history](https://github.com/iAmChump/NullGlyph/releases)
