<#
.SYNOPSIS
Starts this checkout's AppHost for exploratory testing in Chrome, signed in as the E2E fixture Admin.

.DESCRIPTION
Runs the AppHost in the background with the fixture Admin (e2e-admin@example.test) on the Admin allowlist for this run
only (a runtime argument, nothing saved), waits until the web app answers, makes sure the fixture Admin exists, and prints
the web and Api URLs plus the account to sign in with. The Admin's password is the one in
tests/VirtualLeadersGuide.E2E.Tests/TestCredentials.cs and is never printed.

Run it from the checkout under test, in PowerShell (not Git Bash). Stop this checkout's other AppHost and any E2E run
first; the script refuses to start while this checkout's containers or app processes are up. Stop the stack afterwards
with: Get-Process VirtualLeadersGuide.AppHost | Stop-Process
#>
[CmdletBinding()]
param(
    [string]$AdminEmail = 'e2e-admin@example.test',
    [int]$TimeoutSeconds = 240
)

$ErrorActionPreference = 'Stop'
$root = (git rev-parse --show-toplevel).Trim()
Set-Location $root
$root = (Get-Location).ProviderPath # git prints forward slashes; process command lines use backslashes

$running = Get-CimInstance Win32_Process | Where-Object {
    $_.CommandLine -and $_.CommandLine -like "*$root*" -and $_.Name -match 'VirtualLeadersGuide\.(AppHost|Web|Api)|testhost'
}
if ($running) {
    throw "Something from this checkout is already running (PIDs $($running.ProcessId -join ', ')). Ask the user before stopping it."
}

$log = Join-Path $env:TEMP 'vlg-exploratory-apphost.log'
Start-Process dotnet -WindowStyle Hidden -RedirectStandardOutput $log -RedirectStandardError "$log.err" `
    -ArgumentList @('run', '--project', 'src/VirtualLeadersGuide.AppHost', '--', "Parameters:admin-allowlist=$AdminEmail")

# Windows PowerShell 5.1 has no -SkipCertificateCheck; trust the dev certificate instead.
Add-Type -TypeDefinition @'
using System.Net; using System.Security.Cryptography.X509Certificates;
public class TrustDevCert : ICertificatePolicy { public bool CheckValidationResult(ServicePoint s, X509Certificate c, WebRequest r, int p) { return true; } }
'@ -ErrorAction SilentlyContinue
[System.Net.ServicePointManager]::CertificatePolicy = New-Object TrustDevCert

# The web app's port depends on the checkout (the main one is 7186, a linked worktree gets its own), so find it from this
# checkout's own Web process and take the listening port that answers.
$webUrl = $null
$deadline = (Get-Date).AddSeconds($TimeoutSeconds)
while ((Get-Date) -lt $deadline -and -not $webUrl) {
    $web = Get-CimInstance Win32_Process | Where-Object {
        $_.Name -eq 'VirtualLeadersGuide.Web.exe' -and $_.CommandLine -like "*$root*"
    } | Select-Object -First 1
    if ($web) {
        foreach ($port in (Get-NetTCPConnection -OwningProcess $web.ProcessId -State Listen -ErrorAction SilentlyContinue).LocalPort | Sort-Object -Unique) {
            try {
                if ((Invoke-WebRequest "https://localhost:$port/" -UseBasicParsing -TimeoutSec 5).StatusCode -eq 200) { $webUrl = "https://localhost:$port/"; break }
            } catch { }
        }
    }
    if (-not $webUrl) { Start-Sleep -Seconds 3 }
}
if (-not $webUrl) { throw "The web app didn't answer within $TimeoutSeconds seconds. See $log and $log.err." }

# Api's http port: the lower of the two ports the Api process listens on. The web app can answer before Api is listening.
$apiPort = $null
while ((Get-Date) -lt $deadline -and -not $apiPort) {
    $apiPort = Get-Process VirtualLeadersGuide.Api -ErrorAction SilentlyContinue | ForEach-Object {
        Get-NetTCPConnection -OwningProcess $_.Id -State Listen -ErrorAction SilentlyContinue | Select-Object -ExpandProperty LocalPort
    } | Sort-Object -Unique | Select-Object -First 1
    if (-not $apiPort) { Start-Sleep -Seconds 2 }
}
if (-not $apiPort) { throw "The Api never started listening within $TimeoutSeconds seconds. See $log and $log.err." }

$keyLine = dotnet user-secrets list --project src/VirtualLeadersGuide.AppHost 2>$null |
    Where-Object { $_ -match '^Parameters:internal-api-key\s*=' } | Select-Object -First 1
if (-not $keyLine) { throw 'Parameters:internal-api-key is not in the AppHost user-secrets, so the Admin account cannot be created.' }
$env:VLG_SEED_KEY = ($keyLine -split '=', 2)[1].Trim()
$env:VLG_SEED_PASSWORD = (Select-String -Path tests\VirtualLeadersGuide.E2E.Tests\TestCredentials.cs -Pattern 'KnownPassword\s*=\s*"([^"]+)"').Matches[0].Groups[1].Value
$ErrorActionPreference = 'Continue' # Windows PowerShell 5.1 turns a native command's stderr into a terminating error otherwise
try {
    # A 409 means the account already exists, which is what we want.
    $seed = dotnet run --project tools/VirtualLeadersGuide.Tools.SeedUser -- --api-key $env:VLG_SEED_KEY --email $AdminEmail `
        --api-url "http://localhost:$apiPort" --password-env VLG_SEED_PASSWORD 2>&1 | Out-String
} finally {
    Remove-Item Env:VLG_SEED_KEY, Env:VLG_SEED_PASSWORD -ErrorAction SilentlyContinue
}
$seeded = if ($seed -match 'Created') { 'created' } elseif ($seed -match '409') { 'already existed' } else { "UNEXPECTED: $seed" }

"Ready. Web $webUrl  Api http://localhost:$apiPort"
"Sign in as $AdminEmail with the fixture password in tests/VirtualLeadersGuide.E2E.Tests/TestCredentials.cs (account $seeded)."
"Stop with: Get-Process VirtualLeadersGuide.AppHost | Stop-Process"

exit 0
