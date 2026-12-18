param([switch]$SkipAdmin)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot

if (-not $SkipAdmin) {
    Push-Location (Join-Path $root "admin")
    try {
        if (-not (Test-Path "node_modules")) { npm install --no-fund --no-audit }
        npm run build
    } finally {
        Pop-Location
    }
}

dotnet run --project (Join-Path $root "host\OpenDock.Host") -- --headless
