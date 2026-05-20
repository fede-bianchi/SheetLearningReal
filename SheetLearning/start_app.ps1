$ErrorActionPreference = 'Stop'

# Kill any existing dotnet processes
Get-Process -Name dotnet -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Seconds 2

# Start the app with HTTP profile only, capture output
$logFile = 'C:\Users\bianc\Sheetlearning_Project\SheetLearning\SheetLearning\app_output.log'
$proc = Start-Process -FilePath 'dotnet' `
    -ArgumentList 'run', '--project', 'C:\Users\bianc\Sheetlearning_Project\SheetLearning\SheetLearning\src\MusicApp.Web\MusicApp.Web.csproj', '--launch-profile', 'http' `
    -WorkingDirectory 'C:\Users\bianc\Sheetlearning_Project\SheetLearning\SheetLearning' `
    -RedirectStandardOutput $logFile `
    -RedirectStandardError $logFile `
    -WindowStyle Hidden `
    -PassThru

Write-Host "Started PID $($proc.Id), waiting for app..."

# Wait for app to start
for ($i = 0; $i -lt 25; $i++) {
    Start-Sleep -Seconds 2
    try {
        $response = Invoke-WebRequest -Uri 'http://localhost:5254/health' -UseBasicParsing -TimeoutSec 3
        Write-Host "=== APP IS RUNNING ==="
        Write-Host $response.Content
        Write-Host "URL: http://localhost:5254"
        Write-Host "Adminer: http://localhost:8080"
        exit 0
    } catch {
        Write-Host "Waiting... ($($i+1)/25)"
    }
}

Write-Host "=== FAILED TO START ==="
Write-Host "Last 30 lines of log:"
Get-Content $logFile -Tail 30 -ErrorAction SilentlyContinue
exit 1
