# Test section 'pose-sheet'. Tests/TestSdk.ps1 dot-sources this file in the game project folder:
# $project, $root, $tests, $dotnet, $work, Build-Rom and Test-Rom come from the runner.
# [PoseSheet] tiles and transitions match the PNG loaded by Graphics.LoadSheet, without .bin files.
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Graphics/PoseSheet.cs.txt"))
Copy-Item "$tests/Graphics/pose-sheet.lua" .
Copy-Item "$root/Examples/PoseSheets/Resources/portal.png" pose-portal.png
Copy-Item "$root/Examples/PoseSheets/Resources/sparkle.png" pose-sparkle.png
$before = @(Get-ChildItem -Recurse -Filter *.bin | ForEach-Object FullName)
Build-Rom
$after = @(Get-ChildItem -Recurse -Filter *.bin | ForEach-Object FullName | Where-Object { $before -notcontains $_ })
if ($after) { throw "The build wrote .bin files: $($after -join ', ')" }
Test-Rom 'pose-sheet.lua'
& $dotnet build SnesGame.csproj -p:SnesCode=MultiBank -nodeReuse:false --nologo
if ($LASTEXITCODE) { throw 'Multi-bank pose sheet build failed' }
Test-Rom 'pose-sheet.lua'
# A pose that is not a multiple of the sprite size is refused with the file name.
$good = [IO.File]::ReadAllText("$project/Game.cs")
[IO.File]::WriteAllText("$project/Game.cs", $good.Replace('"pose-sparkle.png", 16, 16)]', '"pose-sparkle.png", 16, 24, SpriteSize = 16)]'))
$output = & $dotnet build SnesGame.csproj -nodeReuse:false --nologo 2>&1 | Out-String
if (-not $LASTEXITCODE -or $output -notmatch 'pose-sparkle\.png: PoseSheet: the pose size 16') { throw "Invalid pose size accepted:`n$output" }
[IO.File]::WriteAllText("$project/Game.cs", $good)
Remove-Item -LiteralPath pose-sheet.lua, pose-portal.png, pose-sparkle.png
Write-Host 'Pose sheets: shared block after declared and undeclared changes, resident poses, mirrored Write and full queue verified in VRAM and OAM, single and multi-bank.'
