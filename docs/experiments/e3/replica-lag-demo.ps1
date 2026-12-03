param(
    [string]$BaseUrl = "http://localhost:8080",
    [string]$AdminEmail = "admin@payflow.local",
    [string]$AdminPassword = "ScaleTestAdmin123"
)

$ErrorActionPreference = "Stop"

Write-Host "1. Registering and logging in test user..."
$email = "e3-$([DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds())@payflow.test"
$password = "E3UserPass123"

Invoke-RestMethod -Method Post "$BaseUrl/api/auth/register" -ContentType "application/json" `
    -Body (@{ email = $email; password = $password } | ConvertTo-Json) | Out-Null

$userLogin = Invoke-RestMethod -Method Post "$BaseUrl/api/auth/login" -ContentType "application/json" `
    -Body (@{ email = $email; password = $password } | ConvertTo-Json)
$userHeaders = @{ Authorization = "Bearer $($userLogin.accessToken)" }

$wallet = Invoke-RestMethod -Method Post "$BaseUrl/api/wallets" -Headers $userHeaders -ContentType "application/json" `
    -Body (@{ currency = "NGN" } | ConvertTo-Json)

$adminLogin = Invoke-RestMethod -Method Post "$BaseUrl/api/auth/login" -ContentType "application/json" `
    -Body (@{ email = $AdminEmail; password = $AdminPassword } | ConvertTo-Json)
$adminHeaders = @{
    Authorization = "Bearer $($adminLogin.accessToken)"
    "Idempotency-Key" = "e3-dep-$([Guid]::NewGuid().ToString('N'))"
}

Write-Host "2. Executing 5000 NGN deposit on PRIMARY..."
Invoke-RestMethod -Method Post "$BaseUrl/api/admin/deposits" -Headers $adminHeaders -ContentType "application/json" `
    -Body (@{ destinationWalletId = $wallet.id; amount = 5000; currency = "NGN" } | ConvertTo-Json) | Out-Null

Write-Host "3. Immediately reading balance (PRIMARY / Redis) vs history (REPLICA):"
$balNow = Invoke-RestMethod -Method Get "$BaseUrl/api/wallets/me" -Headers $userHeaders
$histNow = Invoke-RestMethod -Method Get "$BaseUrl/api/wallets/me/history" -Headers $userHeaders
Write-Host ("   t=0.0s -> Balance (Primary): {0} NGN | History Count (Replica): {1}" -f $balNow.balance, $histNow.totalCount)

Start-Sleep -Seconds 3
$histAfter = Invoke-RestMethod -Method Get "$BaseUrl/api/wallets/me/history" -Headers $userHeaders
Write-Host ("   t=3.0s -> History Count (Replica after catch-up): {0}" -f $histAfter.totalCount)
