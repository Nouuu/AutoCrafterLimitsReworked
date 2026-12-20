# Publishes the zip made by pack.ps1, once it is tested in the game. The GitHub release then goes to Nexus Mods by itself.
$ErrorActionPreference = "Stop"
$version = [regex]::Match((Get-Content "$PSScriptRoot\Plugin.cs" -Raw), 'PluginVersion = "(.+?)"').Groups[1].Value
$notes = [regex]::Match((Get-Content "$PSScriptRoot\CHANGELOG.md" -Raw), "(?s)## $([regex]::Escape($version))\r?\n(.+?)(?=\r?\n## |\z)").Groups[1].Value.Trim()
if (-not $notes) { throw "CHANGELOG.md has no entry for $version" }

$notes | gh release create "v$version" "$PSScriptRoot\dist\AutoCrafterLimitsReworked-$version.zip" --repo Nouuu/AutoCrafterLimitsReworked --target main --title $version --notes-file -
