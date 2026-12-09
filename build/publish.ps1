<#
.SYNOPSIS
  Builds the self-contained win-x64 staging folder for PES Connector.

.DESCRIPTION
  Produces a portable folder that runs without a .NET install. It copies the
  license, notices and quick start, then writes SHA256 hashes. It does not build
  an installer, sign anything, install a driver or touch the game.

.EXAMPLE
  powershell -File build/publish.ps1
  powershell -File build/publish.ps1 -Runtime win-x64 -Output D:\stage\pesc

.NOTES
  Windows PowerShell 5.1 and PowerShell 7 both run this script.
#>
[CmdletBinding()]
param(
    [string]$Configuration = 'Release',
    [string]$Runtime = 'win-x64',
    [string]$Output = ''
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($Output)) {
    $Output = Join-Path $root "artifacts/$Runtime"
}

$project = Join-Path $root 'src/PesConnector/PesConnector.csproj'
Write-Host "Publishing $project to $Output"

dotnet publish $project -c $Configuration -r $Runtime --self-contained true `
    -p:DebugType=None -p:DebugSymbols=false -o $Output
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }

foreach ($file in @('LICENSE', 'docs/QUICKSTART.md', 'docs/HEADLESS-TESTING.md', 'docs/THIRD-PARTY-NOTICES.md')) {
    $source = Join-Path $root $file
    if (Test-Path $source) {
        Copy-Item $source (Join-Path $Output (Split-Path -Leaf $file)) -Force
    }
}

$hashFile = Join-Path $Output 'SHA256SUMS.txt'
if (Test-Path $hashFile) { Remove-Item $hashFile }
Get-ChildItem $Output -File | Where-Object { $_.Name -ne 'SHA256SUMS.txt' } |
    Sort-Object Name |
    ForEach-Object {
        $hash = (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        "$hash  $($_.Name)"
    } | Set-Content -Path $hashFile -Encoding ascii

$exe = Join-Path $Output 'PesConnector.exe'
if (-not (Test-Path $exe)) { throw 'PesConnector.exe was not produced.' }

Write-Host ''
Write-Host "Staging folder: $Output"
Write-Host "Hashes:         $hashFile"
Write-Host 'This output is unsigned unless the owner adds a trusted code-signing step.'
Write-Host 'Installer: build/pes-connector.iss (Inno Setup 6, optional).'
