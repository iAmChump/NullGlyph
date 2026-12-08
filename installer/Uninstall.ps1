$ErrorActionPreference = 'Stop'
$directory = $installDirectory
$executable = Join-Path $directory 'NullGlyph.exe'
$uninstaller = Join-Path $directory 'NullGlyph-Uninstall.exe'
$programs = [Environment]::GetFolderPath('Programs')
$registration = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\NullGlyph'

try {
    if (!$quietUninstall) {
        Add-Type -AssemblyName System.Windows.Forms
        $choice = [Windows.Forms.MessageBox]::Show('Uninstall NullGlyph? Your personal settings will be kept.', 'NullGlyph', 'OKCancel', 'Question')
        if ($choice -ne 'OK') { exit 0 }
    }
    if (Get-Process -Name NullGlyph -ErrorAction SilentlyContinue | Where-Object Path -EQ $executable) {
        throw 'Exit NullGlyph from its notification-area icon, then try again.'
    }

    Wait-Process -Id $launcherProcess -Timeout 10 -ErrorAction SilentlyContinue
    if (Test-Path -LiteralPath $executable -PathType Leaf) { Remove-Item -LiteralPath $executable -Force }
    if (Test-Path -LiteralPath $uninstaller -PathType Leaf) { Remove-Item -LiteralPath $uninstaller -Force }
    $notices = Join-Path $directory 'THIRD-PARTY-NOTICES.txt'
    if (Test-Path -LiteralPath $notices -PathType Leaf) { Remove-Item -LiteralPath $notices -Force }
    $profile = Join-Path $directory 'NullGlyph.install'
    if (Test-Path -LiteralPath $profile -PathType Leaf) { Remove-Item -LiteralPath $profile -Force }
    $packDirectory = Join-Path $directory 'packs'
    if (Test-Path -LiteralPath $packDirectory -PathType Container) {
        foreach ($file in @('lucide.json.gz', 'tabler.json.gz', 'ph.json.gz', 'simple-icons.json.gz', 'streamline.json.gz',
            'openmoji.json.gz', 'unicode-emoji.json.gz', 'twemoji.json.gz', 'fluent-emoji-flat.json.gz',
            'noto-animated.json', 'noto-animated.zip', 'blob-community.json', 'blob-community.zip')) {
            $asset = Join-Path $packDirectory $file
            if (Test-Path -LiteralPath $asset -PathType Leaf) { Remove-Item -LiteralPath $asset -Force }
        }
        if (@([IO.Directory]::EnumerateFileSystemEntries($packDirectory)).Count -eq 0) {
            [IO.Directory]::Delete($packDirectory)
        }
    }
    $shell = New-Object -ComObject WScript.Shell
    foreach ($shortcut in Get-ChildItem -LiteralPath $programs -Filter '*.lnk' -File -Force) {
        if ($shortcut.BaseName -notmatch '^(Uninstall )?NullGlyph(?: \((?:[2-9]|[1-9][0-9]|100)\))?$') { continue }
        $target = if ($Matches[1]) { $uninstaller } else { $executable }
        try {
            $link = $shell.CreateShortcut($shortcut.FullName)
            $linkTarget = $link.TargetPath
        } catch [System.Runtime.InteropServices.COMException] {
            continue
        }
        if ($linkTarget -eq $target) { Remove-Item -LiteralPath $shortcut.FullName -Force }
    }
    if ((Test-Path -LiteralPath $directory) -and @([IO.Directory]::EnumerateFileSystemEntries($directory)).Count -eq 0) {
        [IO.Directory]::Delete($directory)
    }
    if ((Test-Path -LiteralPath $registration) -and
        (Get-ItemProperty -LiteralPath $registration -Name InstallLocation).InstallLocation -eq $directory) {
        Remove-Item -LiteralPath $registration
    }
    $location = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'NullGlyph\install-location.txt'
    if ((Test-Path -LiteralPath $location -PathType Leaf) -and [IO.File]::ReadAllText($location) -eq $directory) {
        Remove-Item -LiteralPath $location
    }
    if (!$quietUninstall -and (Test-Path -LiteralPath $directory -PathType Container)) {
        [void][Windows.Forms.MessageBox]::Show("NullGlyph was removed. Other files were kept in:`n$directory", 'NullGlyph', 'OK', 'Information')
    }
} catch {
    if (!$quietUninstall) {
        [void][Windows.Forms.MessageBox]::Show($_.Exception.Message, 'NullGlyph', 'OK', 'Error')
    }
    exit 1
}
