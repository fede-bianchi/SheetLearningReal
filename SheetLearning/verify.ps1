Write-Host "=== Test: login con utente esistente newuser@gmail.com ==="
try {
    $loginBody = '{"email":"newuser@gmail.com","password":"Password123!"}'
    $r = Invoke-WebRequest -Uri 'http://localhost:5254/api/auth/login' -Method POST -Body $loginBody -ContentType 'application/json' -UseBasicParsing
    $data = $r.Content | ConvertFrom-Json
    Write-Host "Login OK - Plan: $($data.user.piano)"
    Write-Host ""

    Write-Host "=== Test: booking senza piano Pro/Ultra ==="
    try {
        $bookBody = '{"slotId":9999,"teacherId":9999}'
        $r = Invoke-WebRequest -Uri 'http://localhost:5254/api/bookings' -Method POST -Body $bookBody -ContentType 'application/json' -Headers @{ Authorization = "Bearer $($data.accessToken)" } -UseBasicParsing
        Write-Host "UNEXPECTED: $($r.StatusCode)"
    } catch {
        $sc = $_.Exception.Response.StatusCode.value__
        $stream = $_.Exception.Response.GetResponseStream()
        $reader = New-Object System.IO.StreamReader($stream)
        $err = $reader.ReadToEnd()
        Write-Host "Booking rejected: $sc"
        Write-Host $err
        $reader.Close()
    }
} catch {
    Write-Host "Login failed"
}
