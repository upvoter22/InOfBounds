# Publishes the current version: builds, updates repo.json, commits, pushes, and
# creates a GitHub release with the plugin zip. Bump <Version> in InOfBounds.csproj first.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

$gh = (Get-Command gh -ErrorAction SilentlyContinue).Source
if (-not $gh) { $gh = 'C:\Program Files\GitHub CLI\gh.exe' }

# Stop before anything changes if GitHub has commits this copy doesn't (e.g. a README edited on the website).
git fetch origin
if ($LASTEXITCODE -ne 0) { throw 'Fetch failed.' }
if (git rev-list HEAD..origin/main) { throw 'GitHub has newer commits: run "git pull --rebase" first, then release again.' }

dotnet build -c Release
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }

$manifest = Get-Content bin\Release\InOfBounds\InOfBounds.json -Raw | ConvertFrom-Json
$version = $manifest.AssemblyVersion
$tag = "v$version"

$repo = 'upvoter22/InOfBounds'
$entry = [ordered]@{
    Author              = $manifest.Author
    Name                = $manifest.Name
    InternalName        = $manifest.InternalName
    AssemblyVersion     = $version
    TestingAssemblyVersion = $version
    Punchline           = $manifest.Punchline
    Description         = $manifest.Description
    ApplicableVersion   = 'any'
    RepoUrl             = "https://github.com/$repo"
    Tags                = $manifest.Tags
    DalamudApiLevel     = $manifest.DalamudApiLevel
    TestingDalamudApiLevel = $manifest.DalamudApiLevel
    LoadPriority        = 0
    IconUrl             = "https://raw.githubusercontent.com/$repo/main/images/icon.png"
    DownloadLinkInstall = "https://github.com/$repo/releases/latest/download/latest.zip"
    DownloadLinkTesting = "https://github.com/$repo/releases/latest/download/latest.zip"
    DownloadLinkUpdate  = "https://github.com/$repo/releases/latest/download/latest.zip"
    IsHide              = $false
    IsTestingExclusive  = $false
    DownloadCount       = 0
    LastUpdate          = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
}
ConvertTo-Json @($entry) -Depth 5 | Set-Content repo.json -Encoding utf8NoBOM

git add -A
git commit -m "Release $tag"
git push origin main
if ($LASTEXITCODE -ne 0) { throw 'Push failed - no release created.' }
& $gh release create $tag bin\Release\InOfBounds\latest.zip --repo $repo --title "In of Bounds $version" --notes "In of Bounds $version"
if ($LASTEXITCODE -ne 0) { throw 'Release failed.' }
"Published $tag"
