param(
    [Parameter(Mandatory = $true)]
    [string]$ProjectId,

    [Parameter(Mandatory = $true)]
    [string]$ImagePath,

    [Parameter(Mandatory = $true)]
    [string]$CredentialsPath,

    [string]$Location = "us-central1"
)

$ErrorActionPreference = "Stop"

$dotnetCmd = Get-Command dotnet -ErrorAction SilentlyContinue
$dotnetExe = if ($dotnetCmd) {
    $dotnetCmd.Source
}
elseif (Test-Path "C:\Program Files\dotnet\dotnet.exe") {
    "C:\Program Files\dotnet\dotnet.exe"
}
else {
    throw "dotnet command not found. Install .NET 8 SDK first."
}

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
Push-Location $scriptDir

try {
    & $dotnetExe run -- --projectId=$ProjectId --location=$Location --imagePath=$ImagePath --credentialsPath=$CredentialsPath
}
finally {
    Pop-Location
}
