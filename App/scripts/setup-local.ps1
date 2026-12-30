param(
    [string]$ServerInstance = '.\SQLEXPRESS',
    [string]$Database = 'DatSanThongMinh'
)
$ErrorActionPreference = 'Stop'
$appRoot = Split-Path -Parent $PSScriptRoot
$configPath = Join-Path $appRoot 'backend/appsettings.Local.json'
$origins = @('http://localhost:8081', 'http://127.0.0.1:8081')
$localAddresses = [System.Net.Dns]::GetHostAddresses([System.Net.Dns]::GetHostName()) |
    Where-Object { $_.AddressFamily -eq [System.Net.Sockets.AddressFamily]::InterNetwork -and -not [System.Net.IPAddress]::IsLoopback($_) }
foreach ($address in $localAddresses) { $origins += "http://$($address.IPAddressToString):8081" }

if (Test-Path -LiteralPath $configPath) {
    $config = Get-Content -LiteralPath $configPath -Raw | ConvertFrom-Json
    $config.Cors.AllowedOrigins = @($config.Cors.AllowedOrigins + $origins | Select-Object -Unique)
    Write-Output 'Giu cau hinh database va khoa JWT local da co; cap nhat CORS.'
} else {
    $connection = [System.Data.SqlClient.SqlConnectionStringBuilder]::new()
    $connection['Data Source'] = $ServerInstance
    $connection['Initial Catalog'] = $Database
    $connection['Integrated Security'] = $true
    $connection['Encrypt'] = $true
    $connection['TrustServerCertificate'] = $true
    $connection['Connect Timeout'] = 5
    $random = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    $keyBytes = New-Object byte[] 48
    try { $random.GetBytes($keyBytes) } finally { $random.Dispose() }
    $config = @{
        ConnectionStrings = @{ DefaultConnection = $connection.ConnectionString }
        Jwt = @{ Key = [Convert]::ToBase64String($keyBytes) }
        Cors = @{ AllowedOrigins = @($origins | Select-Object -Unique) }
    }
    Write-Output 'Da tao cau hinh local: Windows Authentication va khoa JWT ngau nhien.'
}

# Cong thanh toan gia lap (App/payment-gateway): backend va cong dung chung mot khoa HMAC.
# Giu khoa va dia chi da co; chi tao khoa moi khi chua co. Ca hai file Local deu bi git bo qua.
$gatewayConfigPath = Join-Path $appRoot 'payment-gateway/appsettings.Local.json'
$payment = if ($config -is [hashtable]) { $config['PaymentGateway'] } else { $config.PSObject.Properties['PaymentGateway'].Value }
$paymentKey = if ($payment -and $payment.SecretKey) { [string]$payment.SecretKey } else { $null }
if (-not $paymentKey) {
    $random = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    $paymentBytes = New-Object byte[] 32
    try { $random.GetBytes($paymentBytes) } finally { $random.Dispose() }
    $paymentKey = [Convert]::ToBase64String($paymentBytes)
    Write-Output 'Da tao khoa bi mat cho cong thanh toan gia lap.'
}
$gatewayBaseUrl = if ($payment -and $payment.BaseUrl) { [string]$payment.BaseUrl } else { 'http://localhost:5110/api/MockGateway' }
$paymentSection = @{ BaseUrl = $gatewayBaseUrl; SecretKey = $paymentKey }
if ($config -is [hashtable]) { $config['PaymentGateway'] = $paymentSection }
else { $config | Add-Member -NotePropertyName PaymentGateway -NotePropertyValue $paymentSection -Force }

$callbackUrl = 'http://localhost:5100/api/payments/callback'
if (Test-Path -LiteralPath $gatewayConfigPath) {
    $gatewayExisting = Get-Content -LiteralPath $gatewayConfigPath -Raw | ConvertFrom-Json
    if ($gatewayExisting.PaymentGateway.CallbackUrl) { $callbackUrl = [string]$gatewayExisting.PaymentGateway.CallbackUrl }
}
$gatewayConfig = @{ PaymentGateway = @{ SecretKey = $paymentKey; CallbackUrl = $callbackUrl } }

$encoding = [System.Text.UTF8Encoding]::new($false)
[System.IO.File]::WriteAllText($configPath, ($config | ConvertTo-Json -Depth 6), $encoding)
[System.IO.File]::WriteAllText($gatewayConfigPath, ($gatewayConfig | ConvertTo-Json -Depth 6), $encoding)
$envPath = Join-Path $appRoot 'frontend/.env'
if (-not (Test-Path -LiteralPath $envPath)) {
    Copy-Item -LiteralPath (Join-Path $appRoot 'frontend/.env.example') -Destination $envPath
}
Write-Output "Backend: http://localhost:5100/api - Database: $Database"
Write-Output 'Cong thanh toan gia lap: http://localhost:5110 (dotnet run --project .\payment-gateway\PaymentGateway.csproj)'
Write-Output 'Frontend: http://localhost:8081'
Write-Output 'Script khong tao bang, khong sua du lieu, khong thay doi dich vu SQL Server.'
