param([string]$ProjectFile)
$ErrorActionPreference = 'Stop'
# Use deterministic non-uniform data so the built ROM can be checked byte for byte.
$path = Join-Path $PWD 'Resources/BankBoundary.bin'
$data = [byte[]]::new(32769)
[Random]::new(73).NextBytes($data)
[IO.File]::WriteAllBytes($path, $data)
try {
    $log = & dotnet build $ProjectFile --nologo
    $expected = 'BankBoundary.bin: 32769 bytes; maximum 32768 bytes per ROM resource (over by 1 byte).'
    if ($LASTEXITCODE -eq 0 -or !(($log -join "`n").Contains($expected))) {
        throw "Expected diagnostic: $expected`n$log"
    }
    Write-Host $expected

    [Array]::Resize([ref]$data, 32768)
    [IO.File]::WriteAllBytes($path, $data)
    & dotnet build $ProjectFile --nologo
    if ($LASTEXITCODE) { throw 'A ROM resource of exactly 32768 bytes should fit.' }
    $name = [IO.Path]::GetFileNameWithoutExtension($ProjectFile)
    $rom = [IO.File]::ReadAllBytes((Join-Path $PWD "bin/Debug/net10.0/$name.sfc"))
    if (![BitConverter]::ToString($rom).Contains([BitConverter]::ToString($data))) {
        throw 'Full-size resource missing or truncated in the compiled ROM.'
    }
} finally {
    Remove-Item -LiteralPath $path
}
