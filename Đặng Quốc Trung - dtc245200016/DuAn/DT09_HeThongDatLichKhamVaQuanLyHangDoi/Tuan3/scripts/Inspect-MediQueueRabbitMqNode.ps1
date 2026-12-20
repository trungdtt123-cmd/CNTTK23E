#requires -RunAsAdministrator
# Sao chép Erlang cookie service vào thư mục CLI riêng trong Temp; không in nội dung.
param([Parameter(Mandatory = $true)][string]$CliHome)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Start-Transcript -Path (Join-Path (Split-Path -Parent $CliHome) 'rabbitmq-node-inspection.log') -Append | Out-Null
$source = 'C:\Windows\system32\config\systemprofile\.erlang.cookie'
$dest = Join-Path $CliHome '.erlang.cookie'
if (-not (Test-Path -LiteralPath $source)) { throw 'Service cookie file was not found.' }
New-Item -ItemType Directory -Path $CliHome -Force | Out-Null
if (Test-Path -LiteralPath $dest) {
    if ((Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash -ne
        (Get-FileHash -LiteralPath $dest -Algorithm SHA256).Hash) {
        throw 'Dedicated CLI cookie differs from the service cookie; inspect it before replacing.'
    }
}
else { Copy-Item -LiteralPath $source -Destination $dest }
$drive = [IO.Path]::GetPathRoot($CliHome).TrimEnd('\')
$env:HOMEDRIVE = $drive
$env:HOMEPATH = $CliHome.Substring($drive.Length)
$env:USERPROFILE = $CliHome
$env:ERLANG_HOME = 'C:\Program Files\Erlang OTP'
$env:RABBITMQ_NODENAME = 'mediqueue@localhost'
$env:ERL_EPMD_ADDRESS = '127.0.0.1'
$env:RABBITMQ_BASE = 'C:\ProgramData\MediQueue\RabbitMQ'
$sbin = 'C:\ProgramData\MediQueue\RabbitMQ\server\rabbitmq_server-4.4.2\sbin'
& (Join-Path $sbin 'rabbitmq-diagnostics.bat') -n 'mediqueue@localhost' ping
"PING_EXIT=$LASTEXITCODE"
& (Join-Path $sbin 'rabbitmq-diagnostics.bat') -n 'mediqueue@localhost' listeners
"LISTENERS_EXIT=$LASTEXITCODE"
