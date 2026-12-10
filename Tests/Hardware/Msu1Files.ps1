param([string]$Folder, [string]$Name)
# Writes the MSU-1 files of the test next to the ROM: Name.msu (byte i = i * 13 + 1), Name-1.pcm (0.5 s, loop point
# at sample 1000) and Name-3.pcm (0.1 s). A track is "MSU1", the loop sample (32 bits), then 44.1 kHz stereo 16-bit PCM.
$data = [byte[]]::new(64)
for ($i = 0; $i -lt 64; $i++) { $data[$i] = ($i * 13 + 1) -band 255 }
[IO.File]::WriteAllBytes((Join-Path $Folder "$Name.msu"), $data)
function Write-Track([int]$Number, [int]$Samples, [int]$Loop) {
    $bytes = [byte[]]::new(8 + $Samples * 4)
    [Text.Encoding]::ASCII.GetBytes('MSU1').CopyTo($bytes, 0)
    [BitConverter]::GetBytes([uint32]$Loop).CopyTo($bytes, 4)
    for ($i = 0; $i -lt $Samples; $i++) {
        $v = [BitConverter]::GetBytes([int16]([Math]::Sin($i * 2 * [Math]::PI * 440 / 44100) * 8000))
        $bytes[8 + $i * 4] = $v[0]; $bytes[9 + $i * 4] = $v[1]; $bytes[10 + $i * 4] = $v[0]; $bytes[11 + $i * 4] = $v[1]
    }
    [IO.File]::WriteAllBytes((Join-Path $Folder "$Name-$Number.pcm"), $bytes)
}
Write-Track 1 22050 1000
Write-Track 3 4410 0
