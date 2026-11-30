# Measures test coverage for the API and the storefront, and fails under 95%.
#
#   .\scripts\coverage.ps1
#
# Backend: lines, branches and methods of the Storefront.Api assembly, EF
# migrations excluded (generated code; see tests/coverage.runsettings). Needs
# Docker for the integration tests - without it they skip and the numbers drop
# honestly. A method counts as covered once any of its lines ran.
#
# Frontend: every file under src/ is counted, including ones no test imports;
# vitest.config.ts enforces the same floor on lines, statements, branches and
# functions.
#
# Pure ASCII on purpose, like the other scripts here.

[CmdletBinding()]
param(
    [ValidateRange(0, 100)][double]$Minimum = 95
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$failed = $false

# --- Backend --------------------------------------------------------------------
$results = Join-Path $repoRoot 'tests\Storefront.Api.Tests\TestResults'
if (Test-Path $results) { Remove-Item $results -Recurse -Force }

Write-Host 'Backend: running the tests with coverage...'
& dotnet test (Join-Path $repoRoot 'tests\Storefront.Api.Tests\Storefront.Api.Tests.csproj') `
    --settings (Join-Path $repoRoot 'tests\coverage.runsettings') `
    --collect 'XPlat Code Coverage' | Out-Host

if ($LASTEXITCODE -ne 0) {
    Write-Host 'Backend tests failed.' -ForegroundColor Red
    $failed = $true
}

$report = Get-ChildItem $results -Recurse -Filter 'coverage.cobertura.xml' -ErrorAction SilentlyContinue |
    Select-Object -First 1

if ($report) {
    [xml]$cobertura = Get-Content $report.FullName
    $lines = 100 * [double]$cobertura.coverage.'line-rate'
    $branches = 100 * [double]$cobertura.coverage.'branch-rate'

    $allMethods = @($cobertura.SelectNodes('//method'))
    $ranMethods = @($allMethods | Where-Object { [double]$_.'line-rate' -gt 0 })
    $methods = if ($allMethods.Count -gt 0) { 100 * $ranMethods.Count / $allMethods.Count } else { 0 }

    $belowFloor = @($lines, $branches, $methods | Where-Object { $_ -lt $Minimum }).Count -gt 0

    $color = if ($belowFloor) { 'Red' } else { 'Green' }
    Write-Host ('Backend:  lines {0:N1}%  branches {1:N1}%  methods {2:N1}%' -f $lines, $branches, $methods) -ForegroundColor $color

    if ($belowFloor) { $failed = $true }
}
else {
    Write-Host 'Backend: no coverage report was produced.' -ForegroundColor Red
    $failed = $true
}

# --- Frontend -------------------------------------------------------------------
Write-Host 'Frontend: running the tests with coverage...'
Push-Location (Join-Path $repoRoot 'frontend')
try {
    & npm run test:coverage | Out-Host
    if ($LASTEXITCODE -ne 0) {
        Write-Host "Frontend tests failed, or coverage is under the floor in vitest.config.ts." -ForegroundColor Red
        $failed = $true
    }
}
finally {
    Pop-Location
}

if ($failed) { exit 1 }

Write-Host "Coverage is at or above $Minimum% on both sides." -ForegroundColor Green
