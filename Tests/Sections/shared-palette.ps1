# Test section 'shared-palette'. Tests/TestSdk.ps1 dot-sources this file in the game project folder:
# $project, $tests, $root, $dotnet and the helper functions are already set.
# [PoseSheet(SharedPalette)]: the example's three sheets share one sprite palette with exact colors, then the build
# reports too many colors, conflicting indexes and a misplaced ReservedColorIndexes.
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$root/Examples/SharedPalettes/Game.cs"))
Copy-Item "$root/Examples/SharedPalettes/verify.lua" shared-palette.lua
Copy-Item "$root/Examples/SharedPalettes/Resources/*.png" Resources
Copy-Item "$tests/Graphics/shared-conflict.png" Resources
$output = & $dotnet build SnesGame.csproj -nodeReuse:false --nologo -v:n 2>&1 | Out-String
if ($LASTEXITCODE) { throw "Shared palette build failed:`n$output" }
if ($output -notmatch 'shared palette "creatures": 6 colors for 3 sheets, indexes 14 reserved') { throw "Missing shared palette report:`n$output" }
Test-Rom 'shared-palette.lua'
& $dotnet build SnesGame.csproj -p:SnesCode=MultiBank -nodeReuse:false --nologo
if ($LASTEXITCODE) { throw 'Multi-bank shared palette build failed' }
Test-Rom 'shared-palette.lua'
$good = [IO.File]::ReadAllText("$project/Game.cs")
function Test-Refused($source, $pattern, $what) {
    [IO.File]::WriteAllText("$project/Game.cs", $source)
    $output = & $dotnet build SnesGame.csproj -nodeReuse:false --nologo 2>&1 | Out-String
    if (-not $LASTEXITCODE -or $output -notmatch $pattern) { throw "$what accepted:`n$output" }
}
# Reserved indexes leave 1, 14 and 15, which the spark already fills: green, dark and blue find no room.
Test-Refused $good.Replace('ReservedColorIndexes = "14"', 'ReservedColorIndexes = "2-14"') `
    'The shared palette "creatures" needs 6 opaque SNES colors for Resources/slime\.png, Resources/bat\.png, Resources/spark\.png; a sprite palette holds 3 once the reserved indexes are set aside\. Remove 3 colors' 'Too many colors'
# Two KeepColorIndexes sheets with different colors at index 15.
Test-Refused $good.Replace('static int SparkPoses() => 0;', "static int SparkPoses() => 0;`n    [PoseSheet(`"Resources/shared-conflict.png`", 16, 16, SharedPalette = `"creatures`", KeepColorIndexes = true)]`n    static int OtherPoses() => 0;") `
    'Resources/shared-conflict\.png: PoseSheet: pixel \(\d+,\d+\): color index 15 is SNES color \$7c00 here and \$7fff in Resources/spark\.png' 'Conflicting indexes'
Test-Refused $good.Replace('SharedPalette = "creatures", KeepColorIndexes', 'KeepColorIndexes') 'ReservedColorIndexes needs SharedPalette' 'ReservedColorIndexes without SharedPalette'
Test-Refused $good.Replace('ReservedColorIndexes = "14"', 'ReservedColorIndexes = "0"') 'is not an index or a range of indexes from 1 to 15' 'Reserved index 0'
[IO.File]::WriteAllText("$project/Game.cs", $good)
Remove-Item -LiteralPath shared-palette.lua, Resources/slime.png, Resources/bat.png, Resources/spark.png, Resources/shared-conflict.png
Write-Host 'Shared palettes: exact colors on screen, index 0 transparent, one sprite palette for three sheets, another palette at draw time, a reserved index written by the game; too many colors and conflicting indexes refused.'
