#requires -RunAsAdministrator
# Cài một service RabbitMQ mới cho MediQueue. Không thao tác với Docker hay service khác.
param([Parameter(Mandatory = $true)][string]$ArchivePath)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$archive = $ArchivePath
$logPath = Join-Path (Split-Path -Parent $archive) 'rabbitmq-native-install.log'
Start-Transcript -Path $logPath -Append | Out-Null
$expectedHash = 'DEE31C532F3A8CC83AFF202D2C07F0D0C076EA4122D3164BBC2BE17CFF5F331F'
$root = 'C:\ProgramData\MediQueue\RabbitMQ'
$serviceName = 'MediQueueRabbitMQ'
$nodeName = 'mediqueue@localhost'

if (-not (Test-Path -LiteralPath $archive) -or
    (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $expectedHash) {
    throw 'RabbitMQ ZIP missing or SHA-256 mismatch.'
}
if (Get-Service -Name $serviceName -ErrorAction SilentlyContinue) {
    throw "Service $serviceName already exists; inspect it instead of reinstalling."
}
foreach ($port in 5673, 15673, 25673) {
    if (Get-NetTCPConnection -State Listen -LocalPort $port -ErrorAction SilentlyContinue) {
        throw "Port $port is already occupied. No service has been installed."
    }
}

$erlangCandidates = @(Get-ChildItem 'C:\Program Files' -Directory |
    Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName 'bin\erl.exe') })
if ($erlangCandidates.Count -ne 1) { throw 'Expected exactly one Erlang installation.' }
$erlangHome = $erlangCandidates[0].FullName
$otp = & (Join-Path $erlangHome 'bin\erl.exe') -noshell -eval 'erlang:display(erlang:system_info(otp_release)), halt().'
if ($LASTEXITCODE -ne 0 -or ($otp -join '').Trim('"') -ne '28') {
    throw 'Erlang/OTP 28 was not verified.'
}
$oldErlangHome = [Environment]::GetEnvironmentVariable('ERLANG_HOME', 'Machine')
if ($oldErlangHome -and $oldErlangHome -ne $erlangHome) {
    throw 'Existing machine ERLANG_HOME points elsewhere; refusing to overwrite it.'
}
$serverRoot = Join-Path $root 'server'
$configRoot = Join-Path $root 'config'
$logRoot = Join-Path $root 'logs'
$dataRoot = Join-Path $root 'data'
$extractedRoot = Join-Path $serverRoot 'rabbitmq_server-4.4.2'
if (Test-Path -LiteralPath $root) {
    $top = @(Get-ChildItem -LiteralPath $root -Force | Select-Object -ExpandProperty Name | Sort-Object)
    if (($top -join ',') -ne 'config,data,logs,server' -or
        -not (Test-Path -LiteralPath (Join-Path $extractedRoot 'sbin\rabbitmq-service.bat')) -or
        @(Get-ChildItem -LiteralPath $configRoot -Force).Count -ne 0 -or
        @(Get-ChildItem -LiteralPath $dataRoot -Force).Count -ne 0 -or
        @(Get-ChildItem -LiteralPath $logRoot -Force).Count -ne 0) {
        throw "Directory $root contains existing state; inspect it before a repeat install."
    }
    'RESUMING_AFTER_ARCHIVE_EXTRACTION=YES'
}
else {
    foreach ($dir in $root, $serverRoot, $configRoot, $logRoot, $dataRoot) {
        New-Item -ItemType Directory -Path $dir -Force | Out-Null
    }
    Expand-Archive -LiteralPath $archive -DestinationPath $serverRoot
}
$sbin = Join-Path $extractedRoot 'sbin'
$serviceBat = Join-Path $sbin 'rabbitmq-service.bat'
if (-not (Test-Path -LiteralPath $serviceBat)) { throw 'RabbitMQ service script missing after extraction.' }

$config = @'
listeners.tcp.1 = 127.0.0.1:5673
management.tcp.ip = 127.0.0.1
management.tcp.port = 15673
distribution.listener.interface = 127.0.0.1
distribution.listener.port_range.min = 25673
distribution.listener.port_range.max = 25673
'@
$configFile = Join-Path $configRoot 'rabbitmq.conf'
[IO.File]::WriteAllText($configFile, $config + "`n", [Text.UTF8Encoding]::new($false))

if (-not $oldErlangHome) {
    [Environment]::SetEnvironmentVariable('ERLANG_HOME', $erlangHome, 'Machine')
}
$env:ERLANG_HOME = $erlangHome
$env:RABBITMQ_SERVICENAME = $serviceName
$env:RABBITMQ_NODENAME = $nodeName
$env:RABBITMQ_BASE = $root
$env:RABBITMQ_CONFIG_FILE = $configFile
$env:RABBITMQ_LOG_BASE = $logRoot
$env:RABBITMQ_MNESIA_BASE = $dataRoot
$env:RABBITMQ_DIST_PORT = '25673'
$env:RABBITMQ_SERVER_ADDITIONAL_ERL_ARGS = '-kernel inet_dist_use_interface {127,0,0,1}'

& $serviceBat install
if ($LASTEXITCODE -ne 0) { throw "Service install failed with exit code $LASTEXITCODE." }
& (Join-Path $erlangHome 'erts-16.4\bin\erlsrv.exe') set $serviceName -env 'ERL_EPMD_ADDRESS=127.0.0.1'
if ($LASTEXITCODE -ne 0) { throw 'Could not restrict the service EPMD listener to loopback.' }
$service = Get-Service -Name $serviceName -ErrorAction Stop
"INSTALLED_SERVICE=$($service.Name)"
"NODE=$nodeName"
"CONFIG=$configFile"
"DATA=$dataRoot"
"LOGS=$logRoot"

& $serviceBat start
if ($LASTEXITCODE -ne 0) { throw "Service start failed with exit code $LASTEXITCODE." }
Start-Sleep -Seconds 5
$service.Refresh()
"SERVICE_STATUS=$($service.Status)"
if ($service.Status -ne 'Running') { throw 'Native MediQueue service is not Running.' }
