# Test section 'composed-sprites'. Tests/TestSdk.ps1 dot-sources this file in the game project folder:
# $project, $tests, $root, $dotnet, $Mesen and the helper functions are already set.
# Graphics.LoadPoses and SpriteRange.TryDraw: the ComposedSprites example and its version with [PoseSheet], PoseSheet.Load
# and slots counted by the game show the same robots, pixel by pixel, and the same coins on every frame, with no VRAM
# transfer; LoadPoses fills fragmented OBJ memory, poses at the edges of the screen hide the sprites that do not show,
# a small range refuses a pose it cannot hold, SpriteRange.TryDraw with a palette changes only its draw; arguments the
# build cannot read are refused.
$example = [IO.File]::ReadAllText("$root/Examples/ComposedSprites/Game.cs")
Copy-Item "$root/Examples/ComposedSprites/verify.lua" composed-example.lua
Copy-Item "$tests/Graphics/composed-sprites.lua" .
Copy-Item "$root/Examples/ComposedSprites/Resources/*.png" Resources

function Get-RomOutput($script) {
    $out = Join-Path $project 'composed-sprites.txt'
    $p = Start-Process -FilePath $Mesen -WorkingDirectory $project -WindowStyle Hidden -Wait -PassThru -RedirectStandardOutput $out `
        -ArgumentList "--testRunner --timeout=15 bin/Debug/net10.0/SnesGame.sfc $script"
    $lines = @(Get-Content -LiteralPath $out)
    Remove-Item -LiteralPath $out
    if ($p.ExitCode -ne 0) { throw "Mesen: code $($p.ExitCode) ($script) $($lines | Select-Object -Last 3)" }
    $lines
}
$coins = @{}
foreach ($variant in @(@('LoadPoses', $example), @('PoseSheet', [IO.File]::ReadAllText("$tests/Graphics/ComposedSprites.Before.cs.txt")))) {
    [IO.File]::WriteAllText("$project/Game.cs", $variant[1])
    & $dotnet build SnesGame.csproj -nodeReuse:false --nologo
    if ($LASTEXITCODE) { throw "Composed sprites ($($variant[0])) build failed" }
    $frames = @(Get-RomOutput 'composed-example.lua' | Where-Object { $_ -match '^F ' })
    if ($frames.Count -ne 300) { throw "Composed sprites ($($variant[0])): $($frames.Count) frames checked" }
    # The robots are checked pixel by pixel; their tiles differ, so only the coins are compared.
    $coins[$variant[0]] = @($frames | ForEach-Object { $w = $_.Split(' '); "$($w[1]) $($w[4]) $($w[5])" })
}
$difference = Compare-Object $coins['LoadPoses'] $coins['PoseSheet'] -SyncWindow 0 | Select-Object -First 1
if ($difference) { throw "LoadPoses and PoseSheet coins differ: $($difference.InputObject)" }

[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Graphics/ComposedSprites.Edges.cs.txt"))
& $dotnet build SnesGame.csproj -nodeReuse:false --nologo
if ($LASTEXITCODE) { throw 'Composed sprites edges build failed' }
Test-Rom 'composed-sprites.lua'
& $dotnet build SnesGame.csproj -p:SnesCode=MultiBank -nodeReuse:false --nologo
if ($LASTEXITCODE) { throw 'Multi-bank composed sprites build failed' }
Test-Rom 'composed-sprites.lua'

function Test-Refused($source, $pattern, $what) {
    [IO.File]::WriteAllText("$project/Game.cs", $source)
    $output = & $dotnet build SnesGame.csproj -nodeReuse:false --nologo 2>&1 | Out-String
    if (-not $LASTEXITCODE -or $output -notmatch $pattern) { throw "$what accepted:`n$output" }
}
$robotLine = 'var robot = Graphics.LoadPoses("Resources/robot.png", 48, 32, 16);'
if (-not $example.Contains($robotLine)) { throw 'Examples/ComposedSprites/Game.cs: loading line not found' }
$static = "    static string Name = `"robot`";`n    static int Width = 48;`n    static void Main()"
Test-Refused $example.Replace($robotLine, 'var robot = Graphics.LoadPoses("Resources/robot.png", Width, 32, 16);').Replace('    static void Main()', $static) `
    'Game\.cs\(\d+,\d+\).*LoadPoses: write the pose width and height as numbers in the call' 'Width in a variable'
Test-Refused $example.Replace($robotLine, 'var robot = Graphics.LoadPoses("Resources/robot.png", 48, 32, 24);') `
    'LoadPoses: write the sprite size as a number in the call: 8, 16, 32 or 64' 'Sprite size 24'
Test-Refused $example.Replace($robotLine, 'var robot = Graphics.LoadPoses("Resources/robot.png", 40, 32, 16);') `
    'the pose size 40 .{1,3} 32 must be a multiple of the sprite size 16' 'Pose width 40'
Test-Refused $example.Replace($robotLine, 'var robot = Graphics.LoadPoses(Name, 48, 32, 16);').Replace('    static void Main()', $static) `
    'LoadPoses: write the PNG path as a string constant in the call' 'Path in a variable'
Test-Refused $example.Replace($robotLine, 'var robot = Graphics.LoadPoses("Resources/robot.png", 48, 32, 16, Name);').Replace('    static void Main()', $static) `
    'LoadPoses: write the palette name as a string constant in the call' 'Palette name in a variable'
[IO.File]::WriteAllText("$project/Game.cs", $example)
Remove-Item -LiteralPath composed-sprites.lua, composed-example.lua, Resources/robot.png, Resources/coin.png
Write-Host 'Composed sprites: LoadPoses and SpriteRange.TryDraw match [PoseSheet] with counted slots on 300 frames, no VRAM transfer; fragmented OBJ memory, screen edges, small range, palette per draw, single and multi-bank verified; unreadable arguments refused.'
