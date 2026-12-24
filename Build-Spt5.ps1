# Builds the SPT 5.0.0 version, client and server, and packs both for the SPT folder. (_build/bundle/nightvision.bundle comes
# from the Unity project: BuildShaders.Build, Unity 2022.3.)
param([string]$Game = 'D:\games\SPT-5.0.0', [string]$Dotnet = 'dotnet')
$ErrorActionPreference = 'Stop'
$build = Join-Path $PSScriptRoot '_build'
$bundle = Join-Path $build 'bundle/nightvision.bundle'
if (-not (Test-Path $bundle)) { throw 'No _build/bundle/nightvision.bundle: build the shaders in Unity first.' }
foreach ($project in 'K3PSC.Spt5.csproj', 'server/UstAchae.K3PSC.Server.csproj') {
    & $Dotnet build (Join-Path $PSScriptRoot $project) -c Release -nologo "-p:Game=$Game"
    if ($LASTEXITCODE -ne 0) { throw "$project did not build." }
}
$version = [regex]::Match([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Plugin.cs')), 'Stage = "([^"]+)"').Groups[1].Value
$zip = Join-Path $build "K-3PS-C-$version.zip"
if (Test-Path $zip) { Remove-Item $zip }
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$client = 'BepInEx/plugins/UstAchae-K3PSC'
$files = [ordered]@{
    "$client/JustachaeThirdPersonCamera.dll" = Join-Path $build 'bin/JustachaeThirdPersonCamera.dll'
    "$client/nightvision.bundle" = $bundle
    "$client/LICENSE" = Join-Path $PSScriptRoot 'LICENSE'
    'SPT_Runtime/user/mods/UstAchae-K3PSC-Server/UstAchae.K3PSC.Server.dll' = Join-Path $build 'server/UstAchae.K3PSC.Server.dll'
}
$archive = [IO.Compression.ZipFile]::Open($zip, 'Create')
try {
    foreach ($entry in $files.GetEnumerator()) {
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $entry.Value, $entry.Key)
    }
}
finally { $archive.Dispose() }
Get-FileHash $zip -Algorithm SHA256
