<#
  Hilt bootstrap — builds Hilt on your PC.
  Run from the repo folder in PowerShell:
      Set-ExecutionPolicy -Scope Process Bypass; .\bootstrap.ps1
  Options:
      -Drivers   also install ViGEmBus + HidHide with winget (asks for admin)
      -Run       start Hilt when done
#>
param([switch]$Drivers, [switch]$Run)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
function Step($t) { Write-Host "`n== $t" -ForegroundColor Magenta }

Step "Checking .NET 8 SDK"
$hasSdk = $false
try { $hasSdk = (& dotnet --list-sdks) -match '^8\.' } catch {}
if (-not $hasSdk) {
    Write-Host "Installing .NET 8 SDK with winget..."
    winget install --id Microsoft.DotNet.SDK.8 -e --accept-source-agreements --accept-package-agreements
    $env:PATH = [Environment]::GetEnvironmentVariable('PATH', 'Machine') + ';' + [Environment]::GetEnvironmentVariable('PATH', 'User')
}

Step "Downloading SDL3 (official libsdl-org release)"
New-Item -ItemType Directory -Force native | Out-Null
if (-not (Test-Path native\SDL3.dll)) {
    $rel = Invoke-RestMethod https://api.github.com/repos/libsdl-org/SDL/releases/latest -Headers @{ 'User-Agent' = 'hilt-bootstrap' }
    $asset = $rel.assets | Where-Object { $_.name -match '^SDL3-[\d\.]+-win32-x64\.zip$' } | Select-Object -First 1
    if (-not $asset) { throw "Couldn't find the SDL3 win32-x64 zip in the latest release." }
    $zip = Join-Path $env:TEMP $asset.name
    Invoke-WebRequest $asset.browser_download_url -OutFile $zip
    Expand-Archive $zip -DestinationPath native\sdl -Force
    Copy-Item (Get-ChildItem native\sdl -Recurse -Filter SDL3.dll | Select-Object -First 1).FullName native\SDL3.dll
    Write-Host "SDL3 $($rel.tag_name) ready."
} else { Write-Host "SDL3.dll already present." }

if ($Drivers) {
    Step "Installing drivers (ViGEmBus + HidHide)"
    winget install --id ViGEm.ViGEmBus -e --accept-source-agreements --accept-package-agreements
    winget install --id Nefarius.HidHide -e --accept-source-agreements --accept-package-agreements
    Write-Host "If either failed, get them from github.com/nefarius/ViGEmBus and github.com/nefarius/HidHide. Reboot after installing HidHide."
}

Step "Running tests"
dotnet run --project src\Hilt.Tests -c Release
if ($LASTEXITCODE -ne 0) { throw "Tests failed." }

Step "Building Hilt"
dotnet publish src\Hilt.App -c Release -o dist
Copy-Item native\SDL3.dll dist\ -Force
Copy-Item README.md, docs -Destination dist -Recurse -Force

Write-Host "`nDone → $PSScriptRoot\dist\Hilt.exe" -ForegroundColor Green
if ($Run) { Start-Process dist\Hilt.exe }
