# Kiểm tra chỉ đọc hai broker; không thay đổi service, container hoặc message.
$ErrorActionPreference = 'Stop'

$service = Get-Service -Name 'MediQueueRabbitMQ' -ErrorAction SilentlyContinue
if ($null -eq $service) { 'MEDIQUEUE_SERVICE=NOT_INSTALLED' }
else { "MEDIQUEUE_SERVICE=$($service.Status)" }

foreach ($port in 5672, 15672, 5673, 15673, 4369, 25673) {
    $listeners = @(Get-NetTCPConnection -State Listen -LocalPort $port -ErrorAction SilentlyContinue)
    if ($listeners.Count -eq 0) { "PORT_${port}=NOT_LISTENING"; continue }
    foreach ($listener in $listeners) {
        "PORT_${port}=$($listener.LocalAddress):$($listener.LocalPort) PID=$($listener.OwningProcess)"
    }
}

foreach ($port in 15672, 15673) {
    try {
        $response = Invoke-WebRequest -Uri "http://127.0.0.1:$port/" -UseBasicParsing -TimeoutSec 3
        "MANAGEMENT_${port}=$($response.StatusCode)"
    }
    catch { "MANAGEMENT_${port}=UNAVAILABLE" }
}

if (Get-Command docker -ErrorAction SilentlyContinue) {
    try {
        docker ps --filter name=edusubmit-rabbitmq --format '{{.ID}}|{{.Names}}|{{.Status}}|{{.Ports}}'
    }
    catch { 'EDUSUBMIT_CONTAINER=NOT_VERIFIED' }
}
