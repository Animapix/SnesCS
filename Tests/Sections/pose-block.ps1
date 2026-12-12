# Test section 'pose-block'. Tests/TestSdk.ps1 dot-sources this file in the game project folder:
# $project, $tests, $root, $dotnet, $Mesen and the helper functions are already set.
# Graphics.LoadPoseBlock and PoseSheet.Draw: the AnimatedActors example and its version with [PoseSheet], ShowPose and
# Ppu.SetSprite give the same OAM and the same VRAM transfers on every frame, each pixel checked against the PNG; a full
# queue keeps the pose, a palette override changes only its draw and allocates nothing; arguments the build cannot read
# are refused.
$example = [IO.File]::ReadAllText("$root/Examples/AnimatedActors/Game.cs")
Copy-Item "$root/Examples/AnimatedActors/verify.lua" pose-block-example.lua
Copy-Item "$tests/Graphics/pose-block.lua" .
Copy-Item "$root/Examples/AnimatedActors/Resources/actor.png" Resources

# Runs the ROM with a script and returns its output lines.
function Get-RomOutput($script) {
    $out = Join-Path $project 'pose-block.txt'
    $p = Start-Process -FilePath $Mesen -WorkingDirectory $project -WindowStyle Hidden -Wait -PassThru -RedirectStandardOutput $out `
        -ArgumentList "--testRunner --timeout=12 bin/Debug/net10.0/SnesGame.sfc $script"
    $lines = @(Get-Content -LiteralPath $out)
    Remove-Item -LiteralPath $out
    if ($p.ExitCode -ne 0) { throw "Mesen: code $($p.ExitCode) ($script) $($lines | Select-Object -Last 3)" }
    $lines
}
$runs = @{}
foreach ($variant in @(@('LoadPoseBlock', $example), @('PoseSheet', [IO.File]::ReadAllText("$tests/Graphics/PoseBlock.Before.cs.txt")))) {
    [IO.File]::WriteAllText("$project/Game.cs", $variant[1])
    & $dotnet build SnesGame.csproj -nodeReuse:false --nologo
    if ($LASTEXITCODE) { throw "Pose block ($($variant[0])) build failed" }
    $runs[$variant[0]] = @(Get-RomOutput 'pose-block-example.lua' | Where-Object { $_ -match '^F ' })
    if ($runs[$variant[0]].Count -ne 260) { throw "Pose block ($($variant[0])): $($runs[$variant[0]].Count) frames checked" }
}
$difference = Compare-Object $runs['LoadPoseBlock'] $runs['PoseSheet'] -SyncWindow 0 | Select-Object -First 1
if ($difference) { throw "LoadPoseBlock and PoseSheet differ: $($difference.InputObject)" }

[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Graphics/PoseBlock.Queue.cs.txt"))
& $dotnet build SnesGame.csproj -nodeReuse:false --nologo
if ($LASTEXITCODE) { throw 'Pose block queue build failed' }
Test-Rom 'pose-block.lua'
& $dotnet build SnesGame.csproj -p:SnesCode=MultiBank -nodeReuse:false --nologo
if ($LASTEXITCODE) { throw 'Multi-bank pose block build failed' }
Test-Rom 'pose-block.lua'

function Test-Refused($source, $pattern, $what) {
    [IO.File]::WriteAllText("$project/Game.cs", $source)
    $output = & $dotnet build SnesGame.csproj -nodeReuse:false --nologo 2>&1 | Out-String
    if (-not $LASTEXITCODE -or $output -notmatch $pattern) { throw "$what accepted:`n$output" }
}
$heroLine = 'var hero = Graphics.LoadPoseBlock("Resources/actor.png", 32, sharedPalette: "actors");'
if (-not $example.Contains($heroLine)) { throw 'Examples/AnimatedActors/Game.cs: loading line not found' }
$static = "    static string Name = `"actors`";`n    static int Size = 32;`n    static void Main()"
Test-Refused $example.Replace($heroLine, 'var hero = Graphics.LoadPoseBlock("Resources/actor.png", Size, sharedPalette: "actors");').Replace('    static void Main()', $static) `
    'Game\.cs\(\d+,\d+\).*LoadPoseBlock: write the pose size as a number in the call' 'Size in a variable'
Test-Refused $example.Replace($heroLine, 'var hero = Graphics.LoadPoseBlock("Resources/actor.png", 24, sharedPalette: "actors");') `
    'LoadPoseBlock: write the pose size as a number in the call: 8, 16, 32 or 64' 'Size 24'
Test-Refused $example.Replace($heroLine, 'var hero = Graphics.LoadPoseBlock("Resources/actor.png", 32, sharedPalette: Name);').Replace('    static void Main()', $static) `
    'LoadPoseBlock: write the palette name as a string constant in the call' 'Palette name in a variable'
Test-Refused $example.Replace($heroLine, 'var hero = Graphics.LoadPoseBlock("Resources/actor.png", 32, sharedPalette: "");') 'LoadPoseBlock: the palette name is empty' 'Empty palette name'
Test-Refused $example.Replace($heroLine, 'var hero = Graphics.LoadPoseBlock(Name, 32, sharedPalette: "actors");').Replace('    static void Main()', $static) `
    'LoadPoseBlock: write the PNG path as a string constant in the call' 'Path in a variable'
Test-Refused $example.Replace($heroLine, 'var hero = Graphics.LoadPoseBlock("Resources/missing.png", 32, sharedPalette: "actors");') 'PNG not found: Resources/missing\.png' 'Missing PNG'
[IO.File]::WriteAllText("$project/Game.cs", $example)
Remove-Item -LiteralPath pose-block.lua, pose-block-example.lua, Resources/actor.png
Write-Host 'Pose blocks: LoadPoseBlock and Draw give the OAM and VRAM transfers of [PoseSheet] with ShowPose on 260 frames; full queue, palette overrides, single and multi-bank verified; unreadable arguments refused.'
