$ErrorActionPreference = "Stop"
$repoRoot = Split-Path $PSScriptRoot -Parent
Set-Location $repoRoot

function Get-UatSql {
    $queries = @(
        "[?name=='Gateway'].connectionString | [0]",
        "[?name=='ConnectionStrings:Gateway'].connectionString | [0]",
        "[?name=='GatewayDb'].connectionString | [0]"
    )
    foreach ($q in $queries) {
        $value = az webapp config connection-string list --name MOOG-API --resource-group Online-Order-Gateway --query $q -o tsv
        if (-not [string]::IsNullOrWhiteSpace($value) -and $value -ne "None") {
            return $value.Trim()
        }
    }

    $settingNames = @("ConnectionStrings__Gateway", "GATEWAY_SQL_CONNECTION_STRING", "SQLCONNSTR_Gateway")
    $settings = az webapp config appsettings list --name MOOG-API --resource-group Online-Order-Gateway -o json | ConvertFrom-Json
    foreach ($name in $settingNames) {
        $hit = $settings | Where-Object { $_.name -eq $name } | Select-Object -First 1
        if ($hit -and -not [string]::IsNullOrWhiteSpace($hit.value)) {
            return [string]$hit.value
        }
    }
    return $null
}

$sql = Get-UatSql
Write-Host "Application setting names (values not printed):" -ForegroundColor Cyan
foreach ($app in @("MOOG-API", "MOOG-Portal")) {
    $names = az webapp config appsettings list --name $app --resource-group Online-Order-Gateway --query [].name -o tsv
    Write-Host "  $app : $($names -join ', ')"
}
$workerNames = az functionapp config appsettings list --name MOOG-Worker --resource-group Online-Order-Gateway --query [].name -o tsv
Write-Host "  MOOG-Worker : $($workerNames -join ', ')"
Write-Host "Zip deploy does not add/remove those settings."
if ([string]::IsNullOrWhiteSpace($sql)) {
    Write-Host "No Azure SQL connection found on MOOG-API; deploying with -SkipMigrate." -ForegroundColor Yellow
    & (Join-Path $PSScriptRoot "Deploy-Uat.ps1") -SkipMigrate
}
else {
    Write-Host "Using SQL connection from MOOG-API (value not printed)." -ForegroundColor Cyan
    & (Join-Path $PSScriptRoot "Deploy-Uat.ps1") -SqlConnectionString $sql
}
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
