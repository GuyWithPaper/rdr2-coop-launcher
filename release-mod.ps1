# Publishes the group's build of the co-op mod: every launcher installs it the next time its player
# presses Play (Setup.cs reads mod.txt from this project's "mod" release).
#
#   .\release-mod.ps1 -Source C:\path\to\rdr2-coop -Id custom.2
#
# -Source is the mod's source (https://github.com/BigCheeseThe3st/rdr2-coop) with your changes, checked out
# at the release named in its VERSION file; the launcher installs that official release first and puts this
# build's RDR2Coop.dll over it. The mod is GPL-3.0, so the complete source goes up beside the build
# (RDR2-Coop-custom-source.zip: every file git tracks there, as it is on disk now).
# Needs the .NET 9 SDK, git and the GitHub CLI (gh), signed in.
param([Parameter(Mandatory)][string]$Source, [Parameter(Mandatory)][string]$Id)
$ErrorActionPreference = 'Stop'
$repo = 'GuyWithPaper/rdr2-coop-launcher'
if ($Id -notmatch '^[A-Za-z0-9.-]{1,40}$') { throw "-Id is letters, figures, dots and dashes (custom.2)" }
$Source = (Resolve-Path $Source).Path
$base = (Get-Content (Join-Path $Source 'VERSION') -Raw).Trim()

# Built from a copy in a short path: a long one breaks the build tools.
$work = Join-Path $env:TEMP 'rdr2coop-mod-release'
if (Test-Path $work) { Remove-Item $work -Recurse -Force -Confirm:$false }
New-Item -ItemType Directory -Force "$work\m", "$work\up" | Out-Null
Copy-Item (Join-Path $Source 'src'), (Join-Path $Source 'api'), (Join-Path $Source 'VERSION') "$work\m" -Recurse
dotnet build "$work\m\src\RDR2Coop.csproj" -c Release -f net9.0 -v q
if ($LASTEXITCODE -ne 0) { throw "the mod's build failed" }
Copy-Item "$work\m\src\bin\Release\net9.0\RDR2Coop.dll" "$work\up\RDR2Coop.dll"
$sha = (Get-FileHash "$work\up\RDR2Coop.dll" -Algorithm SHA256).Hash.ToLower()
[System.IO.File]::WriteAllText("$work\up\mod.txt", "$base`n$Id`n$sha`n")

# The source: every tracked file as it is on disk (your changes included).
$zip = "$work\up\RDR2-Coop-custom-source.zip"
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [System.IO.Compression.ZipFile]::Open($zip, 'Create')
try {
    foreach ($f in (git -C $Source ls-files)) {
        $full = Join-Path $Source $f
        if (Test-Path $full -PathType Leaf) { [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $full, "rdr2-coop-custom/$f") }
    }
} finally { $archive.Dispose() }

$tags = @(gh release list --repo $repo --limit 200 --json tagName --jq '.[].tagName')
if ($tags -notcontains 'mod') {
    gh release create mod --repo $repo --prerelease --title "The group's co-op mod build" --notes "The build of the RDR2 Co-op mod that the launcher installs (see the README). Not made, signed or supported by the mod's author. Source: RDR2-Coop-custom-source.zip."
    if ($LASTEXITCODE -ne 0) { throw "the mod release wasn't created" }
}
# The dll and the source first, mod.txt last: launchers only move to a build once its files are up.
gh release upload mod --repo $repo --clobber "$work\up\RDR2Coop.dll" $zip
if ($LASTEXITCODE -ne 0) { throw "the upload failed" }
gh release upload mod --repo $repo --clobber "$work\up\mod.txt"
if ($LASTEXITCODE -ne 0) { throw "the upload failed" }
"Published mod build $base $Id ($sha)"
