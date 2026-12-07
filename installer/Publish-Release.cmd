@echo off
setlocal
pushd "%~dp0.."
git rev-parse --is-inside-work-tree >nul 2>&1
if errorlevel 1 (
    echo Open the NullGlyph Git working folder before publishing.
    exit /b 1
)
git remote get-url origin >nul 2>&1
if errorlevel 1 (
    echo Configure origin to the private NullGlyph source repository.
    exit /b 1
)
for /f "delims=" %%L in ('git status --porcelain') do (
    echo Commit your NullGlyph changes before publishing.
    exit /b 1
)
set "NULLGLYPH_BRANCH="
for /f "delims=" %%B in ('git branch --show-current') do set "NULLGLYPH_BRANCH=%%B"
if not defined NULLGLYPH_BRANCH (
    echo Switch to your release branch before publishing.
    exit /b 1
)
set "NULLGLYPH_RELEASE_VERSION="
for /f "delims=" %%V in ('dotnet msbuild NullGlyph.csproj -nologo -getProperty:Version') do set "NULLGLYPH_RELEASE_VERSION=%%V"
set NULLGLYPH_RELEASE_VERSION | findstr /r /x "NULLGLYPH_RELEASE_VERSION=[0-9][0-9]*\.[0-9][0-9]*\.[0-9][0-9]*" >nul
if errorlevel 1 (
    echo NullGlyph.csproj needs a three-part Version such as 1.3.0.
    exit /b 1
)
set "NULLGLYPH_TAG=v%NULLGLYPH_RELEASE_VERSION%"
git show-ref --verify --quiet "refs/tags/%NULLGLYPH_TAG%"
if errorlevel 1 (
    git tag "%NULLGLYPH_TAG%" HEAD
    if errorlevel 1 exit /b 1
)
set "NULLGLYPH_TAG_COMMIT="
set "NULLGLYPH_HEAD_COMMIT="
for /f "delims=" %%S in ('git rev-list -1 "refs/tags/%NULLGLYPH_TAG%"') do set "NULLGLYPH_TAG_COMMIT=%%S"
for /f "delims=" %%S in ('git rev-parse HEAD') do set "NULLGLYPH_HEAD_COMMIT=%%S"
if not "%NULLGLYPH_TAG_COMMIT%"=="%NULLGLYPH_HEAD_COMMIT%" (
    echo %NULLGLYPH_TAG% already points to a different commit. Increase Version before publishing.
    exit /b 1
)
git push --atomic origin "HEAD:refs/heads/%NULLGLYPH_BRANCH%" "refs/tags/%NULLGLYPH_TAG%"
if errorlevel 1 exit /b 1
echo %NULLGLYPH_TAG% pushed. Follow Publish NullGlyph in the source repository Actions tab.
popd
