$ErrorActionPreference = "Stop"
cmd /c "az webapp config set --name MOOG-API --resource-group Online-Order-Gateway --linux-fx-version ""DOTNETCORE|10.0"" -o none"
if ($LASTEXITCODE -ne 0) { throw "Failed to set MOOG-API stack" }
cmd /c "az webapp config set --name MOOG-Portal --resource-group Online-Order-Gateway --linux-fx-version ""DOTNETCORE|10.0"" -o none"
if ($LASTEXITCODE -ne 0) { throw "Failed to set MOOG-Portal stack" }
Write-Output (az webapp config show --name MOOG-API --resource-group Online-Order-Gateway --query linuxFxVersion -o tsv)
Write-Output (az webapp config show --name MOOG-Portal --resource-group Online-Order-Gateway --query linuxFxVersion -o tsv)
