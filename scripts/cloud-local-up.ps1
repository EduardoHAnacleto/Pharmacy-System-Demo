# Brings up the production split - API + MySQL as on Lightsail, images in an
# S3-compatible bucket as in R2, the storefront served the way Cloudflare Pages
# serves it - on this machine. See deploy/local-cloud/docker-compose.yml.
#
#   .\scripts\cloud-local-up.ps1             # everything, Pages emulator in the foreground
#   .\scripts\cloud-local-up.ps1 -NoPages    # containers and build only
#
# Generates deploy/local-cloud/.env.cloudsim with random credentials on first
# run (gitignored, like every .env.*). Nothing to fill in by hand.
#
# Pure ASCII on purpose, like the other scripts here: Windows PowerShell 5.1
# reads a BOM-less .ps1 in the ANSI codepage.

[CmdletBinding()]
param(
    [ValidateRange(1, 65535)][int]$ApiPort = 5101,
    [ValidateRange(1, 65535)][int]$StoragePort = 9100,
    [ValidateRange(1, 65535)][int]$PagesPort = 8788,
    [switch]$NoPages
)

$ErrorActionPreference = 'Stop'

# Pinned: the emulator's behaviour is part of what is being tested.
$wrangler = 'wrangler@4.168.0'

$repoRoot = Split-Path -Parent $PSScriptRoot
$simDir = Join-Path $repoRoot 'deploy\local-cloud'
$envFile = Join-Path $simDir '.env.cloudsim'
$frontend = Join-Path $repoRoot 'frontend'
$composeArgs = @('compose', '--env-file', $envFile, '-f', (Join-Path $simDir 'docker-compose.yml'))

function New-Secret([int]$Length) {
    $alphabet = 'abcdefghijkmnopqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789'
    $bytes = New-Object byte[] $Length
    [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    -join ($bytes | ForEach-Object { $alphabet[$_ % $alphabet.Length] })
}

# --- Ports: refuse anything already answered, on any address -----------------
# Same reasoning as test-up.ps1: a listener on 0.0.0.0 or [::] still answers a
# browser that resolves `localhost` to ::1 first, so binding 127.0.0.1 next to
# it would "succeed" and the browser would talk to the wrong process.
#
# Ports this simulation's own running containers publish are not "busy": a
# second run while it is up must reach `compose up` (a no-op) and rebuild the
# storefront, not refuse its own API.
$ours = @(& docker ps --filter 'label=com.docker.compose.project=storefront-cloudsim' --format '{{.Ports}}' |
    ForEach-Object { [regex]::Matches($_, ':(\d+)->') | ForEach-Object { [int]$_.Groups[1].Value } })

$listeners = [System.Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners()
$busy = @(
    @{ Name = 'API'; Port = $ApiPort },
    @{ Name = 'storage'; Port = $StoragePort },
    @{ Name = 'Pages'; Port = $PagesPort }
) | Where-Object {
    $p = $_.Port
    ($ours -notcontains $p) -and @($listeners | Where-Object { $_.Port -eq $p }).Count -gt 0
}

if ($busy) {
    foreach ($b in $busy) { Write-Host "Port $($b.Port) ($($b.Name)) is already in use." -ForegroundColor Red }
    Write-Host 'Pick others, e.g.  .\scripts\cloud-local-up.ps1 -ApiPort 5201 -StoragePort 9200 -PagesPort 8888'
    exit 1
}

# --- Credentials ---------------------------------------------------------------
if (-not (Test-Path $envFile)) {
    Write-Host 'Generating deploy/local-cloud/.env.cloudsim'
    $lines = @(
        "MYSQL_ROOT_PASSWORD=$(New-Secret 32)",
        'MYSQL_DATABASE=storefront',
        'MYSQL_USER=storefront',
        "MYSQL_PASSWORD=$(New-Secret 32)",
        "JWT_SIGNING_KEY=$(New-Secret 48)",
        "STORAGE_ACCESS_KEY=sim$(New-Secret 12)",
        "STORAGE_SECRET_KEY=$(New-Secret 32)",
        'STORAGE_BUCKET=storefront-images',
        'ADMIN_SEED_USERNAME=admin',
        "ADMIN_SEED_PASSWORD=$(New-Secret 20)"
    )
    [System.IO.File]::WriteAllLines($envFile, $lines)
}

# Ports change per run, credentials do not: the admin account is seeded once.
$kept = Get-Content $envFile | Where-Object { $_ -notmatch '^SIM_(API|STORAGE|PAGES)_PORT=' }
$kept += "SIM_API_PORT=$ApiPort", "SIM_STORAGE_PORT=$StoragePort", "SIM_PAGES_PORT=$PagesPort"
[System.IO.File]::WriteAllLines($envFile, $kept)

# --- Containers ----------------------------------------------------------------
# Native stderr is never redirected (see test-up.ps1): under 'Stop' a docker
# progress line would become a terminating error. Success is the exit code.
Write-Host 'Building and starting API, MySQL and storage (first run takes a few minutes)...'
& docker @composeArgs up --build -d
if ($LASTEXITCODE -ne 0) {
    Write-Host 'docker compose failed; the output above says why.' -ForegroundColor Red
    exit 1
}

# --- Storefront ----------------------------------------------------------------
# Built exactly as for Pages: the API's origin baked in, and the languages - the
# same ENABLED_LOCALES the API reads from .env.cloudsim, so the first paint is
# already in the default one.
Write-Host 'Building the storefront against the local API...'
# Read the way compose reads it, or the page and the API would disagree: quotes
# around the value are not part of it, nor is a " # comment" after one.
# An .env.cloudsim from before the option has no such line: every language.
$localesLine = Get-Content $envFile | Where-Object { $_ -match '^ENABLED_LOCALES=' } | Select-Object -Last 1
$enabledLocales = if ($localesLine) { $localesLine.Substring('ENABLED_LOCALES='.Length).Trim() } else { '' }
if ($enabledLocales -match '^"([^"]*)"' -or $enabledLocales -match "^'([^']*)'") {
    $enabledLocales = $Matches[1]
}
else {
    $enabledLocales = ($enabledLocales -replace '\s+#.*$', '').Trim()
}
Push-Location $frontend
try {
    $env:VITE_API_BASE_URL = "http://127.0.0.1:$ApiPort"
    $env:VITE_ENABLED_LOCALES = "$enabledLocales"
    & npm run build-only
    if ($LASTEXITCODE -ne 0) { throw 'npm run build-only failed.' }
}
finally {
    Remove-Item Env:\VITE_API_BASE_URL -ErrorAction SilentlyContinue
    Remove-Item Env:\VITE_ENABLED_LOCALES -ErrorAction SilentlyContinue
    Pop-Location
}

$admin = (Get-Content $envFile | Where-Object { $_ -match '^ADMIN_SEED_' }) -join ', '

Write-Host ''
Write-Host 'Local cloud simulation is up.' -ForegroundColor Green
Write-Host ''
Write-Host "  Storefront (Pages)  http://127.0.0.1:$PagesPort"
Write-Host "  Admin               http://127.0.0.1:$PagesPort/login"
Write-Host "  API (Lightsail)     http://127.0.0.1:$ApiPort/health/ready"
Write-Host "  Images (R2)         http://127.0.0.1:$StoragePort/storefront-images/..."
Write-Host ''
Write-Host "  Admin credentials are in deploy/local-cloud/.env.cloudsim ($($admin -replace '=.*?(,|$)', '$1'))."
Write-Host ''
Write-Host 'Tear down, data included:'
Write-Host "  docker compose --env-file $envFile -f $simDir\docker-compose.yml down -v"
Write-Host ''

if ($NoPages) {
    Write-Host "Serve the storefront with:  cd frontend; npx --yes $wrangler pages dev dist --ip 127.0.0.1 --port $PagesPort"
    exit 0
}

Write-Host "Starting the Pages emulator ($wrangler). Ctrl+C stops it; the containers keep running."
Push-Location $frontend
try {
    & npx --yes $wrangler pages dev dist --ip 127.0.0.1 --port $PagesPort
}
finally {
    Pop-Location
}
