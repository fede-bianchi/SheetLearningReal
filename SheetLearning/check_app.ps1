try {
    $r = Invoke-WebRequest -Uri 'http://localhost:5254/' -UseBasicParsing -TimeoutSec 5
    Write-Host "Status: $($r.StatusCode)"
    Write-Host "Content length: $($r.Content.Length)"
    if ($r.Content -match '<title>(.*?)</title>') {
        Write-Host "Title: $($matches[1])"
    }
    Write-Host ''
    Write-Host '=== LANDING PAGE OK ==='
} catch {
    Write-Host "FAILED: $($_.Exception.Message)"
}
