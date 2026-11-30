<#
.SYNOPSIS
    One-time local setup for running the API with `dotnet run`.

.DESCRIPTION
    Stores the four settings the API needs in .NET user-secrets (in your user profile,
    outside the repository, so they are never committed):
      ConnectionStrings:Default  SQL Server connection string
      Jwt:SigningKey             random 48-byte key, generated here
      Seed:AdminPassword         password of the "admin" account created on first start
      Seed:DemoPassword          password of the demo accounts kasir1, teknisi1, teknisi2
    Passwords are asked with hidden input. Seed passwords only apply when the database is
    created for the first time; re-running this script on an existing database changes nothing
    there, but it does generate a new signing key (existing tokens stop working).

.EXAMPLE
    ./scripts/setup-dev.ps1
    Uses a local SQL Server Express instance with Windows authentication.

.EXAMPLE
    ./scripts/setup-dev.ps1 -ConnectionString "Server=localhost,1433;Database=ServiceCentre;User Id=sa;Password=<sa password>;TrustServerCertificate=True"
    Uses the SQL Server container from `docker compose up -d db`.
#>
[CmdletBinding()]
param(
    [string] $ConnectionString = 'Server=localhost\SQLEXPRESS;Database=ServiceCentre;Trusted_Connection=True;TrustServerCertificate=True',
    [securestring] $AdminPassword,
    [securestring] $DemoPassword
)

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot '..\src\ServiceCentre.Api'

function ConvertTo-PlainText([securestring] $Secure) {
    [System.Net.NetworkCredential]::new('', $Secure).Password
}

# Uses the parameter when given, otherwise asks with hidden input; same rule either way.
function Get-Password([securestring] $Given, [string] $Prompt) {
    if (-not $Given) { $Given = Read-Host $Prompt -AsSecureString }
    $value = ConvertTo-PlainText $Given
    if ($value.Length -lt 8) { throw "$Prompt must be at least 8 characters." }
    $value
}

$admin = Get-Password $AdminPassword 'Password for the "admin" account'
$demo = Get-Password $DemoPassword 'Password for the demo accounts (kasir1, teknisi1, teknisi2)'

$keyBytes = New-Object byte[] 48
$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
try { $rng.GetBytes($keyBytes) } finally { $rng.Dispose() }

$secrets = [ordered]@{
    'ConnectionStrings:Default' = $ConnectionString
    'Jwt:SigningKey'            = [Convert]::ToBase64String($keyBytes)
    'Seed:AdminPassword'        = $admin
    'Seed:DemoPassword'         = $demo
}

foreach ($entry in $secrets.GetEnumerator()) {
    if ([string]::IsNullOrWhiteSpace($entry.Value)) { throw "$($entry.Key) must not be empty." }
    dotnet user-secrets set $entry.Key $entry.Value --project $project | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Could not set $($entry.Key)." }
    Write-Host "  set $($entry.Key)"
}

Write-Host ''
Write-Host 'Done. Start the API with:  dotnet run --project src/ServiceCentre.Api'
Write-Host 'Then open:                 http://localhost:5288/swagger'
