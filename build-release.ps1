# Builds the zips for a GitHub release into publish/.
#   .\build-release.ps1                       Windows build
#   .\build-release.ps1 -Runtimes win-x64,linux-x64
# The version comes from <InformationalVersion> in TheLostRobotStory.csproj.
param([string[]]$Runtimes = @("win-x64"))

$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

[xml]$project = Get-Content "TheLostRobotStory.csproj"
$version = ($project.Project.PropertyGroup | Where-Object { $_.InformationalVersion } | Select-Object -First 1).InformationalVersion
if (-not $version) { throw "No InformationalVersion in TheLostRobotStory.csproj" }

New-Item -ItemType Directory -Force -Path "publish" | Out-Null

foreach ($rid in $Runtimes) {
    $name = "TheLostRobotStory-$version-$rid"
    $out = "publish/$name"

    if (Test-Path $out) { Remove-Item $out -Recurse -Force }
    if (Test-Path "$out.zip") { Remove-Item "$out.zip" -Force }

    Write-Host "Building $name" -ForegroundColor Cyan
    dotnet publish "TheLostRobotStory.csproj" -c Release -r $rid --self-contained true -p:PublishSingleFile=false -o $out
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed for $rid" }

    # players don't need debug symbols
    Get-ChildItem $out -Filter *.pdb | Remove-Item -Force

    # tar.exe (built into Windows 10+) writes normal / paths in the zip, Compress-Archive on
    # Windows PowerShell writes \ which other unzip tools choke on
    if (Get-Command tar.exe -ErrorAction SilentlyContinue) {
        tar.exe -a -c -f "$out.zip" -C "publish" $name
        if ($LASTEXITCODE -ne 0) { throw "zipping failed for $rid" }
    }
    else {
        Compress-Archive -Path $out -DestinationPath "$out.zip"
    }
    Write-Host "Done: $out.zip" -ForegroundColor Green
}
