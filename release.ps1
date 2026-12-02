# Publishes a new version of the launcher: every installed launcher picks it up the next time it opens
# (Updater.cs reads the newest release's latest.txt).
#
#   1. Raise <Version> in Launcher.csproj and commit.
#   2. .\release.ps1
#
# It builds the exe and the installer that carries it (RDR2CoopLauncherSetup.exe), writes latest.txt (the
# version, then the exe's SHA-256) and creates the GitHub release v<version> with all three. Needs the .NET SDK and the GitHub CLI (gh), signed in.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

$version = ([xml](Get-Content Launcher.csproj)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw "Launcher.csproj's Version must look like 1.2.3 (it is '$version')" }

# Built outside the project folder: a long path there breaks the build tools.
$work = Join-Path $env:TEMP "rdr2coop-launcher-release"
if (Test-Path $work) { Remove-Item $work -Recurse -Force -Confirm:$false }
dotnet build Launcher.csproj -c Release -v q "-p:BaseIntermediateOutputPath=$work\obj\" "-p:MSBuildProjectExtensionsPath=$work\obj\" -o "$work\out"
if ($LASTEXITCODE -ne 0) { throw "the build failed" }

$exe = Join-Path $work "out\RDR2CoopLauncher.exe"
$built = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($exe).ProductVersion
if ($built -ne $version) { throw "the exe says version $built, not $version" }
$sha = (Get-FileHash $exe -Algorithm SHA256).Hash.ToLower()
dotnet build installer\Installer.csproj -c Release -v q "-p:LauncherExe=$exe" "-p:BaseIntermediateOutputPath=$work\iobj\" "-p:MSBuildProjectExtensionsPath=$work\iobj\" -o "$work\setup"
if ($LASTEXITCODE -ne 0) { throw "the installer's build failed" }
$setup = Join-Path $work "setup\RDR2CoopLauncherSetup.exe"
$latest = Join-Path $work "out\latest.txt"
[System.IO.File]::WriteAllText($latest, "$version`n$sha`n")

gh release create "v$version" $setup $exe $latest --title "v$version" --notes "RDR2 Co-op Launcher $version. New here: download RDR2CoopLauncherSetup.exe and run it. Installed launchers update themselves the next time they open."
if ($LASTEXITCODE -ne 0) { throw "the release wasn't created" }
"Published v$version ($sha)"
