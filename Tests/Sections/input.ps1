# Test section 'input'. Tests/TestSdk.ps1 dot-sources this file in the game project folder:
# $project, $root, $tests, $dotnet, $work, Build-Rom and Test-Rom come from the runner.
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Gameplay/ButtonRepeat.cs.txt"))
Copy-Item "$tests/Gameplay/button-repeat.lua" .
Build-Rom
Test-Rom 'button-repeat.lua'
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Gameplay/InputActions.cs.txt"))
Copy-Item "$tests/Gameplay/input-actions.lua" .
Build-Rom
Test-Rom 'input-actions.lua'
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Gameplay/Multitap.cs.txt"))
Build-Rom
$multitapLua = [IO.File]::ReadAllText("$tests/Gameplay/multitap.lua")
foreach ($device in 'Multitap', 'SnesController') {
    [IO.File]::WriteAllText("$project/multitap.lua", $multitapLua.Replace('local multitap = MULTITAP', "local multitap = $(($device -eq 'Multitap').ToString().ToLower())"))
    $p = Start-Process -FilePath $Mesen -WorkingDirectory $project -WindowStyle Hidden -Wait -PassThru -ArgumentList "--testRunner --timeout=12 --Snes.Port1.Type=SnesController --Snes.Port2.Type=$device bin/Debug/net10.0/SnesGame.sfc multitap.lua"
    if ($p.ExitCode -ne 0) { throw "Mesen: code $($p.ExitCode) (multitap.lua, $device)" }
}
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Gameplay/SnesMouse.cs.txt"))
Copy-Item "$tests/Gameplay/snes-mouse.lua" .
Build-Rom
Test-Rom 'snes-mouse.lua'
