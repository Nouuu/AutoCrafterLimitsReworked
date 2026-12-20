# Builds the mod, tests it and zips it into dist\, ready for Vortex and Nexus Mods.

$ErrorActionPreference = "Stop"
$version = [regex]::Match((Get-Content "$PSScriptRoot\Plugin.cs" -Raw), 'PluginVersion = "(.+?)"').Groups[1].Value
$zip = "$PSScriptRoot\dist\AutoCrafterLimitsReworked-$version.zip"

dotnet run --project "$PSScriptRoot\tests" -c Release
if ($LASTEXITCODE) { throw "Build or tests failed" }

New-Item "$PSScriptRoot\dist" -ItemType Directory -Force | Out-Null
Compress-Archive "$PSScriptRoot\bin\Release\netstandard2.1\AutoCrafterLimits.dll" $zip -Force
Write-Host "Created $zip"
