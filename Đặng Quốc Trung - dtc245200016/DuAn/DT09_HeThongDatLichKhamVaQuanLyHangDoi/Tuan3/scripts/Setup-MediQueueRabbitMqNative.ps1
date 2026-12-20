#requires -RunAsAdministrator
# Chỉ cấu hình broker native MediQueue; mật khẩu được tạo ngẫu nhiên và không ghi log.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = 'C:\ProgramData\MediQueue\RabbitMQ'
Start-Transcript -Path (Join-Path $root 'logs\rabbitmq-native-setup.log') -Append | Out-Null
$node = 'mediqueue@localhost'
$cliHome = Join-Path $env:TEMP 'MediQueueNativeSetup\cli'
$serviceCookie = 'C:\Windows\system32\config\systemprofile\.erlang.cookie'
$cliCookie = Join-Path $cliHome '.erlang.cookie'
$sbin = Join-Path $root 'server\rabbitmq_server-4.4.2\sbin'
$ctl = Join-Path $sbin 'rabbitmqctl.bat'
$plugins = Join-Path $sbin 'rabbitmq-plugins.bat'
$secretDir = Join-Path $root 'secrets'

if ((Get-Service MediQueueRabbitMQ -ErrorAction Stop).Status -ne 'Running') { throw 'MediQueueRabbitMQ không chạy.' }
if (-not (Test-Path -LiteralPath $serviceCookie) -or -not (Test-Path -LiteralPath $ctl)) {
    throw 'Thiếu Erlang cookie hoặc CLI của broker native.'
}
New-Item -ItemType Directory -Path $cliHome -Force | Out-Null
if (Test-Path -LiteralPath $cliCookie) {
    if ((Get-FileHash $cliCookie -Algorithm SHA256).Hash -ne (Get-FileHash $serviceCookie -Algorithm SHA256).Hash) {
        throw 'Cookie CLI khác service; không ghi đè cookie có sẵn.'
    }
}
else { Copy-Item -LiteralPath $serviceCookie -Destination $cliCookie }
$drive = [IO.Path]::GetPathRoot($cliHome).TrimEnd('\')
$env:HOMEDRIVE = $drive
$env:HOMEPATH = $cliHome.Substring($drive.Length)
$env:USERPROFILE = $cliHome
$env:ERLANG_HOME = 'C:\Program Files\Erlang OTP'
$env:RABBITMQ_NODENAME = $node
$env:RABBITMQ_BASE = $root
$env:ERL_EPMD_ADDRESS = '127.0.0.1'

& $ctl -n $node await_startup 2>&1 | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Không thể kết nối node native MediQueue.' }
& $plugins -n $node enable rabbitmq_management 2>&1 | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Không thể bật rabbitmq_management.' }
if (-not (Get-NetTCPConnection -State Listen -LocalAddress '127.0.0.1' -LocalPort 15673 -ErrorAction SilentlyContinue)) {
    throw 'Management chưa lắng nghe trên 127.0.0.1:15673.'
}

$vhosts = @(& $ctl -n $node list_vhosts --silent)
if ($LASTEXITCODE -ne 0) { throw 'Không thể đọc danh sách vhost.' }
foreach ($vhost in 'mediqueue', 'mediqueue-test') {
    if ($vhosts -notcontains $vhost) {
        & $ctl -n $node add_vhost $vhost 2>&1 | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "Không thể tạo vhost $vhost." }
    }
}

$users = @(& $ctl -n $node list_users --silent)
if ($LASTEXITCODE -ne 0) { throw 'Không thể đọc danh sách user.' }
foreach ($name in 'mediqueue_admin', 'mediqueue_app', 'mediqueue_test') {
    if ($users -match "^$name\s") { throw "User $name đã tồn tại; không tự đổi mật khẩu." }
}
if (Test-Path -LiteralPath $secretDir) {
    if (@(Get-ChildItem -LiteralPath $secretDir -Force).Count -ne 0) {
        throw 'Thư mục secret đã chứa dữ liệu; không ghi đè.'
    }
}
else { New-Item -ItemType Directory -Path $secretDir | Out-Null }
Add-Type -AssemblyName System.Security

function New-Secret {
    $bytes = New-Object byte[] 48
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    return [Convert]::ToBase64String($bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_')
}
function Save-Secret([string]$name, [string]$value) {
    $plain = [Text.Encoding]::UTF8.GetBytes($value)
    $protected = [System.Security.Cryptography.ProtectedData]::Protect($plain, $null,
        [System.Security.Cryptography.DataProtectionScope]::CurrentUser)
    [IO.File]::WriteAllBytes((Join-Path $secretDir "$name.dpapi"), $protected)
}

$adminPassword = New-Secret
$appPassword = New-Secret
$testPassword = New-Secret
Save-Secret 'mediqueue_admin' $adminPassword
Save-Secret 'mediqueue_app' $appPassword
Save-Secret 'mediqueue_test' $testPassword

foreach ($entry in @(@('mediqueue_admin', $adminPassword), @('mediqueue_app', $appPassword), @('mediqueue_test', $testPassword))) {
    $entry[1] | & $ctl -n $node add_user $entry[0] 2>&1 | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Không thể tạo user $($entry[0])." }
}
& $ctl -n $node set_user_tags mediqueue_admin administrator 2>&1 | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Không thể gán tag administrator.' }
foreach ($vhost in 'mediqueue', 'mediqueue-test') {
    & $ctl -n $node set_permissions -p $vhost mediqueue_admin '.*' '.*' '.*' 2>&1 | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Không thể cấp quyền admin trên $vhost." }
}
$basic = [Convert]::ToBase64String([Text.Encoding]::ASCII.GetBytes("mediqueue_admin:$adminPassword"))
$headers = @{ Authorization = "Basic $basic" }
$permissions = @{ configure = '^mediqueue\.'; write = '^mediqueue\.'; read = '^mediqueue\.' } | ConvertTo-Json -Compress
foreach ($target in @(@('mediqueue', 'mediqueue_app'), @('mediqueue-test', 'mediqueue_test'))) {
    $uri = "http://127.0.0.1:15673/api/permissions/$($target[0])/$($target[1])"
    Invoke-RestMethod -Method Put -Uri $uri -Headers $headers -ContentType 'application/json' -Body $permissions | Out-Null
    $actual = Invoke-RestMethod -Uri $uri -Headers $headers
    if ($actual.configure -ne '^mediqueue\.' -or $actual.write -ne '^mediqueue\.' -or
        $actual.read -ne '^mediqueue\.') {
        throw "Quyền của $($target[1]) chưa khớp."
    }
}

$project = Join-Path (Split-Path -Parent $PSScriptRoot) 'src\MediQueue.Appointment.Api\MediQueue.Appointment.Api.csproj'
$json = @{ RabbitMq = @{ Password = $appPassword } } | ConvertTo-Json -Compress
$json | dotnet user-secrets set --project $project | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Không thể lưu app password vào .NET User Secrets.' }

$actualVhosts = @(& $ctl -n $node list_vhosts --silent)
$actualUsers = @(& $ctl -n $node list_users --silent)
if ($actualVhosts -notcontains 'mediqueue' -or $actualVhosts -notcontains 'mediqueue-test') {
    throw 'Vhost chưa được xác minh sau khi tạo.'
}
foreach ($name in 'mediqueue_admin', 'mediqueue_app', 'mediqueue_test') {
    if (@($actualUsers | Where-Object { $_ -match "^$name\s" }).Count -ne 1) {
        throw "User $name chưa được xác minh sau khi tạo."
    }
}
'NATIVE_SETUP=PASS; VHOSTS=mediqueue,mediqueue-test; USERS=mediqueue_admin,mediqueue_app,mediqueue_test'
'SECRET_STORAGE=DPAPI in ProgramData; APP_SECRET=.NET User Secrets'
