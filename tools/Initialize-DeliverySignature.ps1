param([string]$PublicOrigin = 'http://localhost:5299')
$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../StockMind.csproj'))
$secretsPath = Join-Path $env:APPDATA 'Microsoft/UserSecrets/10d0f272-affb-434d-b39f-93b947ec037a/secrets.json'
$existing = if (Test-Path -LiteralPath $secretsPath) { Get-Content -LiteralPath $secretsPath -Raw | ConvertFrom-Json -AsHashtable } else { @{} }
$values = @{}
if (-not $existing['DeliverySignature:PrivateKey']) {
    $deliveryEcKey = [Security.Cryptography.ECDsa]::Create()
    try {
        $deliveryEcKey.GenerateKey([Security.Cryptography.ECCurve]::CreateFromFriendlyName('nistP256'))
        $values['DeliverySignature:PrivateKey'] = [Convert]::ToBase64String($deliveryEcKey.ExportPkcs8PrivateKey())
        $values['DeliverySignature:KeyId'] = 'delivery-' + [DateTime]::UtcNow.ToString('yyyyMMddHHmmss')
    } finally { if($deliveryEcKey){$deliveryEcKey.Dispose()} }
}
if (-not $existing['DeliverySignature:OtpPepper']) { $values['DeliverySignature:OtpPepper'] = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32)) }
if (-not $existing['DeliverySignature:PublicOrigin']) { $values['DeliverySignature:PublicOrigin'] = $PublicOrigin }
if ($values.Count -gt 0) {
    $values | ConvertTo-Json -Compress | & dotnet user-secrets set --project $project
    if ($LASTEXITCODE -ne 0) { throw 'Could not initialize delivery secrets.' }
}
Write-Output 'Delivery settings are initialized in user-secrets. No existing signing key was replaced.'
