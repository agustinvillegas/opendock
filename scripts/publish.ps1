$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root "dist\host"

Push-Location (Join-Path $root "admin")
try {
    if (-not (Test-Path "node_modules")) { npm install --no-fund --no-audit }
    npm run build
} finally {
    Pop-Location
}

dotnet publish (Join-Path $root "host\OpenDock.Host\OpenDock.Host.csproj") -c Release -r win-x64 --self-contained -o $out

$adminOut = Join-Path $out "admin\dist"
New-Item -ItemType Directory -Force -Path $adminOut | Out-Null
Copy-Item (Join-Path $root "admin\dist\*") $adminOut -Recurse -Force
Write-Host "Published to $out"
