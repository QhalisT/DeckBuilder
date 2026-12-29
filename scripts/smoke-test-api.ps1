$ErrorActionPreference = 'Stop'

$repositoryRoot = Split-Path -Parent $PSScriptRoot
$apiDll = Join-Path $repositoryRoot 'src\DeckBuilder.Api\bin\Release\net10.0\DeckBuilder.Api.dll'
$baseUrl = 'http://127.0.0.1:5187'
$stdoutPath = [System.IO.Path]::GetTempFileName()
$stderrPath = [System.IO.Path]::GetTempFileName()
$api = $null

try {
    if (-not (Test-Path -LiteralPath $apiDll)) {
        throw "API assembly not found at '$apiDll'. Build the solution in Release mode first."
    }

    $api = Start-Process -FilePath 'dotnet' `
        -ArgumentList @($apiDll, '--urls', $baseUrl) `
        -WorkingDirectory $repositoryRoot `
        -RedirectStandardOutput $stdoutPath `
        -RedirectStandardError $stderrPath `
        -PassThru

    $healthy = $false
    for ($attempt = 0; $attempt -lt 30; $attempt++) {
        $api.Refresh()
        if ($api.HasExited) {
            $logs = (Get-Content -LiteralPath $stdoutPath -Raw) + (Get-Content -LiteralPath $stderrPath -Raw)
            throw "API exited with code $($api.ExitCode).`n$logs"
        }

        $response = & curl.exe --fail --silent "$baseUrl/health"
        if ($LASTEXITCODE -eq 0 -and ($response -join '').Trim() -eq '{"status":"ok"}') {
            Write-Output "API health endpoint returned $($response -join '')"
            $healthy = $true
            break
        }

        Start-Sleep -Seconds 1
    }

    if (-not $healthy) {
        $logs = (Get-Content -LiteralPath $stdoutPath -Raw) + (Get-Content -LiteralPath $stderrPath -Raw)
        throw "API health endpoint did not become ready in time.`n$logs"
    }
}
finally {
    if ($null -ne $api) {
        $api.Refresh()
        if (-not $api.HasExited) {
            Stop-Process -Id $api.Id -Force
        }
    }

    Remove-Item -LiteralPath $stdoutPath, $stderrPath -Force -ErrorAction SilentlyContinue
}
