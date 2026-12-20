# Builds the mod and zips it into dist\, ready for Vortex and Nexus Mods.
param([string]$GameDir = "C:\Program Files (x86)\Steam\steamapps\common\The Planet Crafter")

$ErrorActionPreference = "Stop"
$version = [regex]::Match((Get-Content "$PSScriptRoot\Plugin.cs" -Raw), 'PluginVersion = "(.+?)"').Groups[1].Value
$zip = "$PSScriptRoot\dist\AutoCrafterLimitsReworked-$version.zip"

dotnet build $PSScriptRoot -c Release -nologo "-p:GameDir=$GameDir"
if ($LASTEXITCODE) { throw "Build failed" }

New-Item "$PSScriptRoot\dist" -ItemType Directory -Force | Out-Null
Compress-Archive "$PSScriptRoot\bin\Release\netstandard2.1\AutoCrafterLimits.dll" $zip -Force
Write-Host "Created $zip"
