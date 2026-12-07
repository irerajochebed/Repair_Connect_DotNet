# Runs the same k6 load test against the original and the optimized technician listing.
# Use: open PowerShell in the repo root and run   .\loadtests\run-before-after.ps1
# Needs: k6 (winget install k6 --source winget), SQL Server with demo data (see docs/PERFORMANCE.md).

param(
    [int]$Vus = 20,
    [string]$Duration = "60s",
    [string]$BaseUrl = "http://localhost:5202"
)

$ErrorActionPreference = "Stop"

# Find k6 even if this terminal was opened before k6 was installed (PATH not refreshed yet).
$k6 = (Get-Command k6 -ErrorAction SilentlyContinue).Source
if (-not $k6) {
    $k6 = @("$env:ProgramFiles\k6\k6.exe", "${env:ProgramFiles(x86)}\k6\k6.exe", "$env:LOCALAPPDATA\Microsoft\WinGet\Links\k6.exe") |
        Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $k6) { throw "k6 not found. Install it with: winget install k6 --source winget" }
New-Item -ItemType Directory -Force -Path "docs/performance/results" | Out-Null

function Wait-ForApi {
    for ($i = 0; $i -lt 60; $i++) {
        try {
            Invoke-WebRequest -UseBasicParsing "$BaseUrl/api/categories" -TimeoutSec 2 | Out-Null
            return
        } catch { Start-Sleep -Seconds 1 }
    }
    throw "The API did not start at $BaseUrl"
}

function Invoke-Run([string]$Label, [string]$Optimized) {
    Write-Host "=== $Label (OptimizedTechnicianQuery=$Optimized) ===" -ForegroundColor Cyan
    $env:Performance__OptimizedTechnicianQuery = $Optimized
    $env:ASPNETCORE_URLS = $BaseUrl
    $env:ASPNETCORE_ENVIRONMENT = "Development"   # loads User Secrets (connection string, demo data)
    # Printing every SQL query to the console slows the API down; keep only warnings during the test.
    ${env:Logging__LogLevel__Default} = "Warning"
    ${env:Logging__LogLevel__Microsoft.EntityFrameworkCore} = "Warning"
    ${env:Logging__LogLevel__Microsoft.AspNetCore} = "Warning"
    $api = Start-Process dotnet -ArgumentList "run", "-c", "Release", "--no-launch-profile" `
        -PassThru -WindowStyle Minimized
    try {
        Wait-ForApi
        # Warm-up so the first (slow) requests do not count.
        & $k6 run --quiet -e BASE_URL=$BaseUrl -e LABEL="$Label-warmup" -e VUS=2 -e DURATION=10s loadtests/technicians-available.js | Out-Null
        & $k6 run -e BASE_URL=$BaseUrl -e LABEL=$Label -e VUS=$Vus -e DURATION=$Duration loadtests/technicians-available.js
    } finally {
        Stop-Process -Id $api.Id -Force -ErrorAction SilentlyContinue
        Get-Process RepairConnect -ErrorAction SilentlyContinue | Stop-Process -Force
        Remove-Item Env:Performance__OptimizedTechnicianQuery -ErrorAction SilentlyContinue
    }
}

Invoke-Run -Label "baseline" -Optimized "false"
Invoke-Run -Label "optimized" -Optimized "true"
Remove-Item "docs/performance/results/*-warmup.*" -ErrorAction SilentlyContinue
Write-Host "Results saved in docs/performance/results (baseline.txt, optimized.txt)." -ForegroundColor Green
