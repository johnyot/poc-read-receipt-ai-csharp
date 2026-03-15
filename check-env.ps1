param(
    [string]$ImagePath = "input/test.jpg",
    [string]$CredentialsPath = "my-receipt-api-65cf36b6482b.json"
)

$ErrorActionPreference = "Stop"

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
Push-Location $scriptDir

try {
    Write-Host "[1/4] Checking dotnet command..."
    $dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
    $dotnetExe = if ($dotnet) {
        $dotnet.Source
    }
    elseif (Test-Path "C:\Program Files\dotnet\dotnet.exe") {
        "C:\Program Files\dotnet\dotnet.exe"
    }
    else {
        $null
    }

    if (-not $dotnetExe) {
        Write-Host "[ERROR] dotnet command not found." -ForegroundColor Red
        Write-Host "Install .NET 8 SDK first (example: winget install Microsoft.DotNet.SDK.8)." -ForegroundColor Yellow
        exit 1
    }
    Write-Host "[OK] dotnet found: $dotnetExe"

    Write-Host "[2/4] Checking .NET SDK version..."
    $versionText = (& $dotnetExe --version).Trim()
    Write-Host "Detected dotnet SDK version: $versionText"
    $majorVersion = [int]($versionText.Split('.')[0])
    if ($majorVersion -lt 8) {
        Write-Host "[ERROR] .NET SDK 8 or newer is required." -ForegroundColor Red
        exit 1
    }

    Write-Host "[3/4] Checking credentials file..."
    if (-not (Test-Path $CredentialsPath)) {
        Write-Host "[ERROR] Credentials file not found: $CredentialsPath" -ForegroundColor Red
        exit 1
    }
    Write-Host "[OK] Credentials file found: $CredentialsPath"

    Write-Host "[4/4] Checking input image file..."
    if (-not (Test-Path $ImagePath)) {
        Write-Host "[ERROR] Input image file not found: $ImagePath" -ForegroundColor Red
        exit 1
    }
    Write-Host "[OK] Input image file found: $ImagePath"

    Write-Host ""
    Write-Host "[OK] Environment is ready." -ForegroundColor Green
    Write-Host "Next command:" -ForegroundColor Cyan
    Write-Host ".\run.ps1 -ProjectId <PROJECT_ID> -ImagePath $ImagePath -CredentialsPath $CredentialsPath"
}
finally {
    Pop-Location
}
