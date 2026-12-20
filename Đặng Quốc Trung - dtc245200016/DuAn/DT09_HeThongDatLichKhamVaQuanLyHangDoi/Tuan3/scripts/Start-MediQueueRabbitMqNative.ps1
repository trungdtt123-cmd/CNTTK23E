#requires -RunAsAdministrator
# Khởi động lại duy nhất service MediQueue đã cấu hình; không đụng Docker.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Start-Transcript -Path (Join-Path $env:TEMP 'MediQueueNativeSetup\rabbitmq-native-start.log') -Append | Out-Null

$name = 'MediQueueRabbitMQ'
$service = Get-Service -Name $name -ErrorAction Stop
$erlsrv = 'C:\Program Files\Erlang OTP\erts-16.4\bin\erlsrv.exe'
$definition = & $erlsrv list $name
if (($definition -join "`n") -notmatch 'RABBITMQ_BASE=C:\\ProgramData\\MediQueue\\RabbitMQ' -or
    ($definition -join "`n") -notmatch 'inet_dist_use_interface' -or
    ($definition -join "`n") -notmatch 'ERL_EPMD_ADDRESS=127\.0\.0\.1') {
    throw 'Service is not the expected loopback-only MediQueue node.'
}
if ($service.Status -eq 'Stopped') { Start-Service -Name $name }
for ($attempt = 0; $attempt -lt 90; $attempt++) {
    if (Get-NetTCPConnection -State Listen -LocalPort 5673 -ErrorAction SilentlyContinue) { break }
    Start-Sleep -Seconds 1
}
$service = Get-Service -Name $name
if ($service.Status -ne 'Running') { throw 'MediQueue service is not Running.' }
foreach ($port in 4369, 25673) {
    $listeners = @(Get-NetTCPConnection -State Listen -LocalPort $port -ErrorAction SilentlyContinue)
    if ($listeners.Count -eq 0 -or
        @($listeners | Where-Object { $_.LocalAddress -notin @('127.0.0.1', '::1') }).Count -ne 0) {
        Stop-Service -Name $name
        throw "Port $port is not restricted to loopback; stopped the MediQueue service."
    }
}
if (-not (Get-NetTCPConnection -State Listen -LocalAddress '127.0.0.1' -LocalPort 5673 -ErrorAction SilentlyContinue)) {
    throw 'Service is running with Erlang ports on loopback, but AMQP 5673 did not open; inspect node log.'
}
"SERVICE=$name STATUS=$($service.Status)"
