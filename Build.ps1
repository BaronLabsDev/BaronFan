# Baut BaronFan (keine Adminrechte nötig).
#   .\Build.ps1                      -> .\build\BaronFan.exe
#   .\Build.ps1 -Package             -> zusätzlich .\release\BaronFan-<Version>-win-x64.zip
param(
    [string]$OutDir = (Join-Path $PSScriptRoot 'build'),
    [switch]$Package,
    [string]$Version = '1.1.3'
)
$ErrorActionPreference = 'Stop'

$src = Join-Path $PSScriptRoot 'src'
$lib = Join-Path $PSScriptRoot 'lib\LibreHardwareMonitorLib.dll'

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw '.NET Framework 4.x Compiler (csc.exe) nicht gefunden.' }
if (-not (Test-Path -LiteralPath $lib)) { throw "Fehlt: $lib" }

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$exe = Join-Path $OutDir 'BaronFan.exe'
$files = @(Get-ChildItem -LiteralPath $src -Filter '*.cs' | Sort-Object Name | ForEach-Object { $_.FullName })
# Sprachdateien (src\lang\*.json) als Ressource "BaronFan.lang.<datei>" in die EXE einbetten
$resources = @(Get-ChildItem -LiteralPath (Join-Path $src 'lang') -Filter '*.json' | Sort-Object Name | ForEach-Object { "/resource:$($_.FullName),BaronFan.lang.$($_.Name)" })
if ($resources.Count -eq 0) { throw 'Keine Sprachdateien in src\lang gefunden.' }

$cscArgs = @(
    '/nologo', '/target:winexe', '/optimize+', '/platform:x64', '/langversion:5', '/codepage:65001', '/utf8output', '/warn:4',
    "/win32manifest:$(Join-Path $src 'app.manifest')",
    "/win32icon:$(Join-Path $PSScriptRoot 'assets\BaronFan.ico')",
    '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll',
    '/r:System.Management.dll', '/r:System.Web.Extensions.dll', '/r:System.Xml.dll',
    "/out:$exe"
) + $resources + $files

& $csc @cscArgs
if ($LASTEXITCODE -ne 0) { throw "Kompilierung fehlgeschlagen (Code $LASTEXITCODE)." }

Copy-Item -LiteralPath $lib -Destination $OutDir -Force
foreach ($doc in 'LICENSE', 'THIRD-PARTY-NOTICES.md', 'README.md', 'LIESMICH.md') {
    $p = Join-Path $PSScriptRoot $doc
    if (Test-Path -LiteralPath $p) { Copy-Item -LiteralPath $p -Destination $OutDir -Force }
}
Write-Host "OK: $exe" -ForegroundColor Green

if ($Package) {
    $relDir = Join-Path $PSScriptRoot 'release'
    New-Item -ItemType Directory -Force -Path $relDir | Out-Null
    $zip = Join-Path $relDir "BaronFan-$Version-win-x64.zip"
    if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
    Compress-Archive -Path (Join-Path $OutDir '*') -DestinationPath $zip
    Write-Host "Paket: $zip" -ForegroundColor Green
}
