@echo off
setlocal
for %%I in ("%~dp0..") do set "NULLGLYPH_PROJECT=%%~fI"
set "NULLGLYPH_PAYLOAD=%NULLGLYPH_PROJECT%\bin\installer-payload"
set "NULLGLYPH_RELEASES=%NULLGLYPH_PROJECT%\Releases"
set "NULLGLYPH_COMPILER=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "NULLGLYPH_FRAMEWORK=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
set "NULLGLYPH_WPF=%NULLGLYPH_FRAMEWORK%\WPF"
set "NULLGLYPH_VERSION="
for /f "delims=" %%V in ('dotnet msbuild "%NULLGLYPH_PROJECT%\NullGlyph.csproj" -nologo -getProperty:Version') do set "NULLGLYPH_VERSION=%%V"
if not defined NULLGLYPH_VERSION exit /b 1

rem An optional argument supplies a local NuGet feed for offline builds.
if "%~1"=="" (
    call :publish
) else (
    call :publish --source "%~1"
)
if errorlevel 1 exit /b 1

set "NULLGLYPH_PACK_RESOURCES=%NULLGLYPH_PAYLOAD%\PackResources.rsp"
type nul > "%NULLGLYPH_PACK_RESOURCES%"
for %%P in ("%NULLGLYPH_PROJECT%\app\packs\*") do (
    >> "%NULLGLYPH_PACK_RESOURCES%" echo "/resource:%%~fP,pack/%%~nxP"
)

set "NULLGLYPH_VERSION_SOURCE=%NULLGLYPH_PAYLOAD%\InstallerVersion.cs"
> "%NULLGLYPH_VERSION_SOURCE%" echo using System.Reflection;
>> "%NULLGLYPH_VERSION_SOURCE%" echo [assembly: AssemblyTitle^("NullGlyph Setup"^)]
>> "%NULLGLYPH_VERSION_SOURCE%" echo [assembly: AssemblyProduct^("NullGlyph"^)]
>> "%NULLGLYPH_VERSION_SOURCE%" echo [assembly: AssemblyVersion^("%NULLGLYPH_VERSION%.0"^)]
>> "%NULLGLYPH_VERSION_SOURCE%" echo [assembly: AssemblyFileVersion^("%NULLGLYPH_VERSION%.0"^)]
>> "%NULLGLYPH_VERSION_SOURCE%" echo [assembly: AssemblyInformationalVersion^("%NULLGLYPH_VERSION%"^)]

set "NULLGLYPH_NOTICES=%NULLGLYPH_PAYLOAD%\THIRD-PARTY-NOTICES.txt"
> "%NULLGLYPH_NOTICES%" type "%NULLGLYPH_PROJECT%\LICENSE"
>> "%NULLGLYPH_NOTICES%" echo.
>> "%NULLGLYPH_NOTICES%" echo NullGlyph third-party notices
>> "%NULLGLYPH_NOTICES%" echo Installer emoji artwork: preview frames from Google's Animated Noto Emoji ^(CC BY 4.0^).
>> "%NULLGLYPH_NOTICES%" echo Cropped from the included Animated Noto GIFs. See noto-animated below for source and license.
for %%L in ("%NULLGLYPH_PROJECT%\app\licenses\*.txt") do (
    >> "%NULLGLYPH_NOTICES%" echo.
    >> "%NULLGLYPH_NOTICES%" echo %%~nL
    >> "%NULLGLYPH_NOTICES%" type "%%~fL"
    >> "%NULLGLYPH_NOTICES%" echo.
)

if not exist "%NULLGLYPH_RELEASES%" mkdir "%NULLGLYPH_RELEASES%"
set "NULLGLYPH_SETUP=%NULLGLYPH_RELEASES%\NullGlyph-Setup-%NULLGLYPH_VERSION%.exe"
"%NULLGLYPH_COMPILER%" /nologo /target:winexe /platform:x64 /optimize+ ^
    "/out:%NULLGLYPH_PAYLOAD%\NullGlyph-Uninstall.exe" "/win32icon:%NULLGLYPH_PROJECT%\NullGlyph.ico" ^
    "/resource:%~dp0Uninstall.ps1,Uninstall.ps1" "%~dp0UninstallLauncher.cs"
if errorlevel 1 exit /b 1
"%NULLGLYPH_COMPILER%" /nologo /target:winexe /platform:x64 /optimize+ /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:Microsoft.CSharp.dll ^
    "/reference:%NULLGLYPH_FRAMEWORK%\System.Xaml.dll" "/reference:%NULLGLYPH_WPF%\WindowsBase.dll" ^
    "/reference:%NULLGLYPH_WPF%\PresentationCore.dll" "/reference:%NULLGLYPH_WPF%\PresentationFramework.dll" ^
    "/out:%NULLGLYPH_SETUP%" "/win32icon:%NULLGLYPH_PROJECT%\NullGlyph.ico" ^
    "/resource:%NULLGLYPH_PAYLOAD%\NullGlyph.exe,NullGlyph.exe" "/resource:%NULLGLYPH_PAYLOAD%\NullGlyph-Uninstall.exe,NullGlyph-Uninstall.exe" ^
    "/resource:%NULLGLYPH_NOTICES%,THIRD-PARTY-NOTICES.txt" "/resource:%~dp0SetupWindow.xaml,SetupWindow.xaml" ^
    "/resource:%~dp0Rocket.png,Rocket.png" "/resource:%~dp0Ghost.png,Ghost.png" "/resource:%~dp0Party.png,Party.png" ^
    @"%NULLGLYPH_PACK_RESOURCES%" "%~dp0Setup.cs" "%~dp0SetupWizard.cs" "%~dp0RunningInstall.cs" "%NULLGLYPH_PROJECT%\InstallProfile.cs" "%NULLGLYPH_VERSION_SOURCE%"
if errorlevel 1 exit /b 1
echo %NULLGLYPH_SETUP%
exit /b 0

:publish
dotnet publish "%NULLGLYPH_PROJECT%\NullGlyph.csproj" --configuration Release --runtime win-x64 --self-contained true --output "%NULLGLYPH_PAYLOAD%" ^
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:ExternalGlyphPacks=true %*
exit /b %errorlevel%
