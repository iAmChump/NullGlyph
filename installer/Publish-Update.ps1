param(
    [Parameter(Mandatory)][string]$Repository,
    [Parameter(Mandatory)][string]$Tag
)

$ErrorActionPreference = 'Stop'
if ($Repository -notmatch '^[A-Za-z0-9-]+/[A-Za-z0-9_.-]+$' -or
    $Tag -notmatch '^v(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})$') {
    throw 'Expected a GitHub owner/repository and a tag such as v1.3.0.'
}
if (!$env:GH_TOKEN) { throw 'Set NULLGLYPH_RELEASE_TOKEN in the private source repository Actions secrets.' }
$version = $Tag.Substring(1)
$visibility = gh repo view $Repository --json visibility --jq '.visibility'
if ($LASTEXITCODE -ne 0 -or $visibility -ne 'PUBLIC') {
    throw 'The installer destination must be the public downloads repository.'
}

$latest = Invoke-WebRequest "https://api.github.com/repos/$Repository/releases/latest" -SkipHttpErrorCheck -TimeoutSec 30
if ($latest.StatusCode -eq 200) {
    $last = $latest.Content | ConvertFrom-Json
    if ($last.tag_name -notmatch '^v[0-9]+\.[0-9]+\.[0-9]+$') {
        throw 'The latest download release does not have a NullGlyph version tag.'
    }
    if ([version]$last.tag_name.Substring(1) -gt [version]$version) {
        throw "The current download release is already newer than $Tag."
    }
    if ($last.tag_name -eq $Tag) {
        if (@($last.assets.name) -contains 'latest.json' -and @($last.assets.name) -contains "NullGlyph-Setup-$version.exe") {
            Write-Output "$Tag has already been published."
            return
        }
        throw "$Tag is public but incomplete. Publish a new version to replace it."
    }
} elseif ($latest.StatusCode -ne 404) {
    throw "GitHub returned HTTP $($latest.StatusCode) while checking the latest release."
}

$releaseFolder = Join-Path (Split-Path -Parent $PSScriptRoot) 'Releases'
$installer = Get-Item -LiteralPath (Join-Path $releaseFolder "NullGlyph-Setup-$version.exe")
if ($installer.VersionInfo.ProductVersion -ne $version) { throw 'The built installer version does not match its release tag.' }
$manifest = Join-Path $releaseFolder 'latest.json'
[ordered]@{
    version = $version
    size = $installer.Length
    sha256 = (Get-FileHash -LiteralPath $installer.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
} | ConvertTo-Json | Set-Content -LiteralPath $manifest -Encoding utf8NoBOM

$draft = gh release view $Tag --repo $Repository --json isDraft 2>$null
if ($LASTEXITCODE -eq 0) {
    if (!(($draft | ConvertFrom-Json).isDraft)) { throw "$Tag is already published." }
    gh release upload $Tag $installer.FullName $manifest --repo $Repository --clobber
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    gh release edit $Tag --repo $Repository --draft=false --latest
} else {
    gh release create $Tag $installer.FullName $manifest --repo $Repository --latest --title "NullGlyph $version" --notes "Windows x64 installer for NullGlyph $version."
}
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
