# Test section 'shared-sheets'. Tests/TestSdk.ps1 dot-sources this file in the game project folder:
# $project, $tests, $root, $dotnet and the helper functions are already set.
# Graphics.LoadSheet(path, frameSize, sharedPalette): the example, its [PoseSheet] version, a group with both APIs and
# both loading orders give the exact PNG colors on one sprite palette; then the build refuses arguments it cannot read
# and a group of more than 15 colors.
$example = [IO.File]::ReadAllText("$root/Examples/SharedSheets/Game.cs")
Copy-Item "$root/Examples/SharedSheets/verify.lua" shared-sheets.lua
Copy-Item "$root/Examples/SharedSheets/Resources/*.png" Resources
Copy-Item "$tests/Graphics/shared-sheet-colors.png" Resources
$heroLine = '        var hero = Graphics.LoadSheet("Resources/hero.png", 32, sharedPalette: "actors");'
$sparkLine = '        var spark = Graphics.LoadSheet("Resources/spark.png", 16, sharedPalette: "actors");'
if (-not $example.Contains($heroLine) -or -not $example.Contains($sparkLine)) { throw 'Examples/SharedSheets/Game.cs: loading lines not found' }
$reversed = $example.Replace($heroLine, '#HERO#').Replace($sparkLine, $heroLine).Replace('#HERO#', $sparkLine)
$poses = [IO.File]::ReadAllText("$tests/Graphics/SharedSheets.PoseSheet.cs.txt")
$mixed = [IO.File]::ReadAllText("$tests/Graphics/SharedSheets.Mixed.cs.txt")
$heroPoses = '        var hero = PoseSheet.Load(Sheets.HeroPoses());'
$sparkSheet = '        var spark = Graphics.LoadSheet("Resources/spark.png", 16, sharedPalette: "actors");'
$mixedReversed = $mixed.Replace($sparkSheet, '#SPARK#').Replace($heroPoses, $sparkSheet).Replace('#SPARK#', $heroPoses)
foreach ($variant in @(@('LoadSheet', $example), @('LoadSheet, reversed order', $reversed), @('PoseSheet', $poses),
        @('LoadSheet then PoseSheet', $mixed), @('PoseSheet then LoadSheet', $mixedReversed))) {
    [IO.File]::WriteAllText("$project/Game.cs", $variant[1])
    $output = & $dotnet build SnesGame.csproj -nodeReuse:false --nologo -v:n 2>&1 | Out-String
    if ($LASTEXITCODE) { throw "Shared sheets ($($variant[0])) build failed:`n$output" }
    if ($output -notmatch 'shared palette "actors": 6 colors for 2 sheets\.') { throw "Shared sheets ($($variant[0])): missing palette report:`n$output" }
    Test-Rom 'shared-sheets.lua'
}
[IO.File]::WriteAllText("$project/Game.cs", $example)
& $dotnet build SnesGame.csproj -p:SnesCode=MultiBank -nodeReuse:false --nologo
if ($LASTEXITCODE) { throw 'Multi-bank shared sheets build failed' }
Test-Rom 'shared-sheets.lua'

# In a VideoScene, three visits get the same images back.
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Graphics/SharedSheets.Scene.cs.txt"))
Copy-Item "$tests/Graphics/shared-sheets-scene.lua" .
& $dotnet build SnesGame.csproj -nodeReuse:false --nologo
if ($LASTEXITCODE) { throw 'Shared sheets scene build failed' }
Test-Rom 'shared-sheets-scene.lua'

function Test-Refused($source, $pattern, $what) {
    [IO.File]::WriteAllText("$project/Game.cs", $source)
    $output = & $dotnet build SnesGame.csproj -nodeReuse:false --nologo 2>&1 | Out-String
    if (-not $LASTEXITCODE -or $output -notmatch $pattern) { throw "$what accepted:`n$output" }
}
# A third sheet in another class, never loaded, still belongs to the group: twelve more colors make 18.
Test-Refused ($example + "`nstatic class Effects { public static SpriteImage? Load() => Graphics.LoadSheet(`"Resources/shared-sheet-colors.png`", 16, sharedPalette: `"actors`"); }") `
    'The shared palette "actors" needs 18 opaque SNES colors for Resources/hero\.png, Resources/spark\.png, Resources/shared-sheet-colors\.png; a sprite palette holds 15\. Remove 3 colors or split the group' 'Too many colors'
Test-Refused $example.Replace('"Resources/hero.png", 32', 'HeroFile, 32').Replace('    static void Main()', "    static string HeroFile = `"Resources/hero.png`";`n    static void Main()") `
    'Game\.cs\(\d+,\d+\).*write the PNG path as a string constant in the call' 'Path in a variable'
Test-Refused $example.Replace('16, sharedPalette: "actors"', '16, sharedPalette: Group').Replace('    static void Main()', "    static string Group = `"actors`";`n    static void Main()") `
    'Game\.cs\(\d+,\d+\).*write the palette name as a string constant in the call' 'Palette name in a variable'
Test-Refused $example.Replace('16, sharedPalette: "actors"', '16, sharedPalette: ""') 'the palette name is empty' 'Empty palette name'
Test-Refused $example.Replace('Resources/spark.png', 'Resources/missing.png') 'LoadSheet: PNG not found: Resources/missing\.png' 'Missing PNG'
[IO.File]::WriteAllText("$project/Game.cs", $example)
Remove-Item -LiteralPath shared-sheets.lua, shared-sheets-scene.lua, Resources/hero.png, Resources/spark.png, Resources/shared-sheet-colors.png
Write-Host 'Shared sheets: LoadSheet with a shared palette gives the exact colors on one sprite palette, as [PoseSheet] does, in both loading orders, with both APIs in one group and across scene visits; unreadable arguments and too many colors refused.'
