# Run locally as the Windows user who installed the MediQueue native broker.
# This script never reads or changes RabbitMQ or MediQueue application data.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Security
$path = 'C:\ProgramData\MediQueue\RabbitMQ\secrets\mediqueue_admin.dpapi'
if (-not (Test-Path -LiteralPath $path)) { throw 'Native broker administrator credential was not found.' }
$cipher = [IO.File]::ReadAllBytes($path)
$plain = [System.Security.Cryptography.ProtectedData]::Unprotect(
    $cipher, $null, [System.Security.Cryptography.DataProtectionScope]::CurrentUser)
Write-Host 'MediQueue native RabbitMQ administrator password:'
Write-Host ([Text.Encoding]::UTF8.GetString($plain))
