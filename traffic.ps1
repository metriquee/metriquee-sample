# Generates a mix of traffic against the sample API so every dashboard view has data:
# successful CRUD, 4xx, 5xx, unhandled exceptions, slow calls, masked bodies.
param(
    [string]$BaseUrl = "http://localhost:5080",
    [int]$Rounds = 20
)

$ErrorActionPreference = "SilentlyContinue"
function Invoke-Sample([string]$Method, [string]$Path, $Body = $null) {
    $req = @{ Method = $Method; Uri = "$BaseUrl$Path"; UseBasicParsing = $true; TimeoutSec = 15 }
    if ($Body) { $req.Body = ($Body | ConvertTo-Json -Compress); $req.ContentType = "application/json" }
    try { (Invoke-WebRequest @req).StatusCode } catch { [int]$_.Exception.Response.StatusCode }
}

for ($i = 1; $i -le $Rounds; $i++) {
    $codes = @(
        Invoke-Sample GET  "/api/orders"
        Invoke-Sample GET  "/api/orders/1"
        Invoke-Sample GET  "/api/orders/999"
        Invoke-Sample POST "/api/orders" @{ customer = "Customer $i"; amount = (10 * $i); cardNumber = "4111111111111111" }
        Invoke-Sample POST "/api/orders" @{ customer = ""; amount = 0 }
        Invoke-Sample POST "/api/auth/login" @{ email = "dev@example.com"; password = "wrong-$i" }
        Invoke-Sample POST "/api/auth/login" @{ email = "dev@example.com"; password = "letmein" }
        Invoke-Sample GET  "/api/demo/random"
        Invoke-Sample GET  "/api/demo/slow?ms=$(Get-Random -Minimum 100 -Maximum 1200)"
    )
    if ($i % 4 -eq 0) { $codes += Invoke-Sample GET "/api/demo/error" }
    if ($i % 7 -eq 0) { $codes += Invoke-Sample GET "/api/demo/nested-error" }
    if ($i % 10 -eq 0) { $codes += Invoke-Sample GET "/api/demo/big" }
    if ($i % 5 -eq 0) { $codes += Invoke-Sample POST "/api/demo/checkout" @{ userId = "u-$i"; email = "user$i@example.com"; tenant = "acme"; amount = (400 * ($i % 4)) } }
    Write-Host ("round {0,3}: {1}" -f $i, ($codes -join " "))
}
