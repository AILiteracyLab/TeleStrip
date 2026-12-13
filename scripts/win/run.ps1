# Starts the dev build with the arguments staged in .dev\run-args.txt.
$root = Join-Path $env:USERPROFILE 'telestrip'
$exe = "$root\src\Telestrip\bin\Debug\net8.0-windows\Telestrip.exe"
$argFile = "$root\.dev\run-args.txt"
$argLine = if (Test-Path $argFile) { (Get-Content $argFile -Raw).Trim() } else { '' }
if ($argLine) { Start-Process -FilePath $exe -ArgumentList $argLine } else { Start-Process -FilePath $exe }
