# Runs every section, or only those whose name contains one of the words of -Only,
# for example -Only "labels sprites". Each section prints its duration.
# A full run starts the sections in parallel; -Serial runs them one after another.
# -Exact matches whole section names only.
param([Parameter(Mandatory=$true)][string]$Mesen, [string]$Only = '', [switch]$Serial, [switch]$Exact)
$ErrorActionPreference = 'Stop'
$filter = @($Only -split '[\s,;]+' | Where-Object { $_ })
$script:sections = @()
$script:ran = 0
function Section([string]$name, [scriptblock]$body) {
    if ($script:sections -notcontains $name) { $script:sections += $name }
    if ($filter -and -not ($filter | Where-Object { if ($Exact) { $name -eq $_ } else { $name -like "*$_*" } })) { return }
    $script:ran++
    $watch = [Diagnostics.Stopwatch]::StartNew()
    # Dot-sourced: the section shares the variables and functions of the script.
    . $body
    Write-Host ("[{0}] {1:F1} s" -f $name, $watch.Elapsed.TotalSeconds)
}
$root = Split-Path $PSScriptRoot
$dotnet = (Get-Command dotnet.exe).Source
$Mesen = (Resolve-Path -LiteralPath $Mesen).ProviderPath
if (-not $filter -and -not $Serial) {
    # Full run: each section runs in its own copy of this script, with its own work folder,
    # several at a time. The longest sections start first.
    $names = @([regex]::Matches([IO.File]::ReadAllText($PSCommandPath), "(?m)^\s+Section '([^']+)'") | ForEach-Object { $_.Groups[1].Value } | Select-Object -Unique)
    $longest = 'ldtk','gameplay','sram','audio','input','mode7','sprites','screen-fade','raster-effect','ownership','game-math','game-clock','unpack','text','color-math','diagnostics','players'
    $names = @($longest | Where-Object { $names -contains $_ }) + @($names | Where-Object { $longest -notcontains $_ })
    $limit = [Math]::Max(2, [Math]::Min(16, [Environment]::ProcessorCount / 2))
    $logs = Join-Path ([IO.Path]::GetTempPath()) ("SnesCS logs " + [guid]::NewGuid())
    New-Item -ItemType Directory -Path $logs | Out-Null
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $running = @{}
    $failed = @()
    $queue = [Collections.Generic.Queue[string]]::new([string[]]$names)
    while ($queue.Count -or $running.Count) {
        while ($queue.Count -and $running.Count -lt $limit) {
            $name = $queue.Dequeue()
            $arguments = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -Mesen `"$Mesen`" -Only $name -Exact"
            $running[$name] = Start-Process powershell.exe -ArgumentList $arguments -WindowStyle Hidden -PassThru `
                -RedirectStandardOutput "$logs\$name.txt" -RedirectStandardError "$logs\$name.err.txt"
            # Reading the handle now keeps the exit code available after the process ends.
            $null = $running[$name].Handle
        }
        Start-Sleep -Milliseconds 200
        foreach ($name in @($running.Keys)) {
            $process = $running[$name]
            if (-not $process.HasExited) { continue }
            $process.WaitForExit()
            $running.Remove($name)
            $line = Select-String -Path "$logs\$name.txt" -Pattern "^\[$name\] " | Select-Object -Last 1
            if ($process.ExitCode) {
                $failed += $name
                Write-Host "[$name] FAILED, exit code $($process.ExitCode)" -ForegroundColor Red
                Get-Content "$logs\$name.txt", "$logs\$name.err.txt" -Tail 30 | Write-Host
            } else { Write-Host ($(if ($line) { $line.Line } else { "[$name] done" })) }
        }
    }
    Write-Host ("{0} sections in {1:F0} s, {2} at a time." -f $names.Count, $watch.Elapsed.TotalSeconds, $limit)
    if ($failed) { Write-Host "Logs: $logs"; throw "Failed sections: $($failed -join ', ')" }
    Remove-Item -LiteralPath $logs -Recurse -Force
    return
}
$work = Join-Path ([IO.Path]::GetTempPath()) ("SnesCS test " + [guid]::NewGuid())
$template = Join-Path $root 'Templates/Game'
$project = Join-Path $work 'Templates/Game'
New-Item -ItemType Directory -Force -Path $project | Out-Null
function Build-Rom {
    & $dotnet build SnesGame.csproj -nodeReuse:false --nologo
    if ($LASTEXITCODE) { throw "Build failed in $project" }
}
function Test-Rom($script) {
    $rom = 'bin/Debug/net10.0/SnesGame.sfc'
    $p = Start-Process -FilePath $Mesen -WorkingDirectory $project -WindowStyle Hidden -Wait -PassThru -ArgumentList "--testRunner --timeout=12 $rom $script"
    if ($p.ExitCode -ne 0) { throw "Mesen: code $($p.ExitCode) ($script)" }
}
$savedEnvironment = @{}
foreach ($name in 'PATH','DOTNET_CLI_HOME','DOTNET_ADD_GLOBAL_TOOLS_TO_PATH','NUGET_PACKAGES',
                  'DOTNET_CLI_TELEMETRY_OPTOUT','DOTNET_NOLOGO','SNES_BASH','PVSNESLIB_HOME','MSYSTEM','MESEN_EXE') {
    $savedEnvironment[$name] = [Environment]::GetEnvironmentVariable($name, 'Process')
}
Push-Location $project
try {
    Copy-Item "$template/*.cs","$template/SnesGame.csproj","$template/Directory.Build.targets" .
    Copy-Item -LiteralPath "$template/Resources" -Destination $project -Recurse
    Copy-Item -LiteralPath "$root/NuGet/NuGet.Config" -Destination $work
    # The compiler sources without their build output.
    robocopy "$root/Compiler" "$work/Compiler" /E /XD bin obj /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "Copy of the compiler sources failed" }
    $global:LASTEXITCODE = 0
    Copy-Item -LiteralPath "$root/SDK","$root/Native" -Destination $work -Recurse
    $env:PATH = "$(Split-Path $dotnet);$env:SystemRoot\System32;$env:SystemRoot"
    $env:DOTNET_CLI_HOME = Join-Path $work 'profile'
    # Do not register this temporary profile's tools directory in the Windows user PATH.
    $env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
    $env:NUGET_PACKAGES = Join-Path $work 'packages'
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    $env:DOTNET_NOLOGO = '1'
    foreach ($name in 'SNES_BASH','PVSNESLIB_HOME','MSYSTEM','MESEN_EXE') {
        [Environment]::SetEnvironmentVariable($name, $null, 'Process')
    }
    # Shared by several sections, so that each one can run alone.
    Copy-Item "$PSScriptRoot\Shared\success-marker.lua" success-marker.lua
    New-Item -ItemType Directory -Path "$project/Dialogues" | Out-Null
    Copy-Item "$PSScriptRoot/Graphics/window-font.png" .
    Section 'resources' {
        & "$PSScriptRoot/Compiler/ResourceSize.ps1" SnesGame.csproj
    }
    Section 'players' {
        $source = [IO.File]::ReadAllText("$project\Player.cs")
        $pattern = 'const int Speed\s*=\s*\d+\s*;'
        if ($source -notmatch $pattern) { throw 'Speed constant not found in Player.cs' }
        $lua = [IO.File]::ReadAllText("$PSScriptRoot\Gameplay\two-players.lua")
        foreach ($speed in 2,4) {
            [IO.File]::WriteAllText("$project\Player.cs", ($source -replace $pattern,"const int Speed = $speed;"))
            [IO.File]::WriteAllText("$project\test.lua", "local speed = $speed" + [Environment]::NewLine + $lua)
            Build-Rom
            Test-Rom 'test.lua'
            $sha = [Security.Cryptography.SHA256]::Create()
            try { $hash = [BitConverter]::ToString($sha.ComputeHash([IO.File]::ReadAllBytes("$project\bin\Debug\net10.0\SnesGame.sfc"))).Replace("-","") }
            finally { $sha.Dispose() }
            if ($speed -eq 2) { $original = $hash }
            elseif ($hash -eq $original) { throw 'Same ROM after changing the speed' }
            Write-Host "Speed $speed verified in Mesen. SHA-256 $hash"
        }
    }
    Section 'mode7' {
        Copy-Item "$PSScriptRoot/Graphics/mode7-board.bin" Resources
        Copy-Item "$PSScriptRoot/Graphics/mode7-camera.lua" .
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Graphics/Mode7Camera.cs.txt"))
        foreach ($region in 'PAL','NTSC') {
            & $dotnet build SnesGame.csproj -p:SnesRegion=$region -nodeReuse:false --nologo
            if ($LASTEXITCODE) { throw "Mode 7 camera build failed ($region)" }
            Test-Rom 'mode7-camera.lua'
        }
        Copy-Item "$PSScriptRoot/Graphics/mode7-perspective.lua" .
        # WriteAllText gives Game.cs a new timestamp, so MSBuild recompiles instead of reusing the camera test.
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Graphics/Mode7Perspective.cs.txt"))
        foreach ($region in 'PAL','NTSC') {
            & $dotnet build SnesGame.csproj -p:SnesRegion=$region -nodeReuse:false --nologo
            if ($LASTEXITCODE) { throw "Mode 7 perspective build failed ($region)" }
            Test-Rom 'mode7-perspective.lua'
        }
        Remove-Item -LiteralPath Resources/mode7-board.bin
    }
    Section 'packed-vram' {
        # Kept out of Resources so that later tests do not embed it.
        Copy-Item "$PSScriptRoot/Graphics/packed-vram.bin" .
        $packedBytes = [IO.File]::ReadAllBytes("$project/packed-vram.bin") -join ','
        [IO.File]::WriteAllText("$project/packed-vram.lua", "local expected = {$packedBytes}`n" + [IO.File]::ReadAllText("$PSScriptRoot/Graphics/packed-vram.lua"))
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Graphics/PackedVram.cs.txt"))
        $log = & $dotnet build SnesGame.csproj -nodeReuse:false --nologo
        if ($LASTEXITCODE) { $log; throw 'Packed VRAM build failed' }
        if (-not ($log -match 'packed-vram\.bin: 1124 raw bytes, \d+ packed bytes')) { $log; throw 'Packed VRAM size report missing' }
        Test-Rom 'packed-vram.lua'
        [IO.File]::WriteAllText("$project/Game.cs", "using SuperNes;`nstatic class Game { static void Main() { string file = `"packed-vram.bin`"; Video.LoadPackedVram(file, 0x1000); } }")
        $log = & $dotnet build SnesGame.csproj -nodeReuse:false --nologo
        if (!$LASTEXITCODE -or -not ($log -match 'Video\.LoadPackedVram needs its file name written in the call')) { $log; throw 'Expected the packed VRAM path diagnostic' }
        Remove-Item -LiteralPath packed-vram.bin, packed-vram.lua
        Write-Host 'Packed VRAM: compressed, raw and partial blocks, block ranges and PNG tiles verified in VRAM.'
    }
    Section 'unpack' {
        # Kept out of Resources so that later tests do not embed them.
        Copy-Item "$PSScriptRoot/Graphics/unpack.bin", "$PSScriptRoot/Graphics/unpack-one.bin" .
        $unpackBytes = [IO.File]::ReadAllBytes("$project/unpack.bin") -join ','
        [IO.File]::WriteAllText("$project/unpack.lua", "local expected = {$unpackBytes}`n" + [IO.File]::ReadAllText("$PSScriptRoot/Graphics/unpack.lua"))
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Graphics/Unpack.cs.txt"))
        $log = & $dotnet build SnesGame.csproj -nodeReuse:false --nologo
        if ($LASTEXITCODE) { $log; throw 'Unpack build failed' }
        if (-not ($log -match 'unpack\.bin: 28549 raw bytes, \d+ packed bytes')) { $log; throw 'Unpack size report missing' }
        Test-Rom 'unpack.lua'
        & $dotnet build SnesGame.csproj -p:SnesCode=MultiBank -nodeReuse:false --nologo
        if ($LASTEXITCODE) { throw 'Multi-bank unpack build failed' }
        Test-Rom 'unpack.lua'
        # A raw filler moves the first compressed chunk to the end of a bank and the next ones to the following bank.
        [IO.File]::WriteAllBytes("$project/Resources/unpack-filler.bin", [byte[]]::new(26000))
        & $dotnet build SnesGame.csproj -nodeReuse:false --nologo
        if ($LASTEXITCODE) { throw 'Unpack bank boundary build failed' }
        Test-Rom 'unpack.lua'
        Remove-Item -LiteralPath Resources/unpack-filler.bin
        [IO.File]::WriteAllText("$project/Game.cs", "using SuperNes;`nstatic class Game { static void Main() { string file = `"unpack.bin`"; Packed.Unpack(file, new byte[4]); } }")
        $log = & $dotnet build SnesGame.csproj -nodeReuse:false --nologo
        if (!$LASTEXITCODE -or -not ($log -match 'Packed\.Unpack needs its file name written in the call')) { $log; throw 'Expected the unpack path diagnostic' }
        Remove-Item -LiteralPath unpack.bin, unpack-one.bin, unpack.lua
        Write-Host 'Packed files: 28,549 bytes and PNG tiles expanded into WRAM identical to the source, single and multi-bank, across a bank boundary.'
    }
    Section 'transfer-queue' {
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Graphics/TransferQueue.cs.txt"))
        Copy-Item "$PSScriptRoot/Graphics/transfer-queue.lua" .
        Build-Rom
        Test-Rom 'transfer-queue.lua'
        Remove-Item -LiteralPath transfer-queue.lua
        Write-Host 'Transfer queue: refusals, capacity, budget per frame, order, palette and PNG tiles verified, DMA within vertical blank.'
    }
    Section 'dynamic-sprites' {
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Graphics/DynamicSprite.cs.txt"))
        Copy-Item "$PSScriptRoot/Graphics/dynamic-sprite.lua","$PSScriptRoot/Graphics/dynamic-frames.png" .
        Build-Rom
        Test-Rom 'dynamic-sprite.lua'
        & $dotnet build SnesGame.csproj -p:SnesCode=MultiBank -nodeReuse:false --nologo
        if ($LASTEXITCODE) { throw 'Multi-bank dynamic sprite build failed' }
        Test-Rom 'dynamic-sprite.lua'
        Remove-Item -LiteralPath dynamic-sprite.lua, dynamic-frames.png
        Write-Host 'Dynamic sprites: frames, copies, mirrored drawing and full queue verified in VRAM and OAM, single and multi-bank.'
    }
    Section 'labels' {
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Debugger/MesenLabels.cs.txt"))
        # Add's parameters may share their addresses with other frames: take their labels from the file.
        function Test-Labels($properties) {
            & $dotnet build SnesGame.csproj @properties -nodeReuse:false --nologo
            if ($LASTEXITCODE) { throw "Debugger labels build failed: $properties" }
            $mlb = Get-Content 'bin/Debug/net10.0/SnesGame.mlb'
            $lua = [IO.File]::ReadAllText("$PSScriptRoot/Debugger/mesen-labels.lua")
            foreach ($name in 'amount','bonus','total') {
                $line = $mlb | Where-Object { $f = $_.Split(':', 4); $f.Count -eq 4 -and ($f[3] -split '\\n') -contains "Game.Add.$name" } | Select-Object -First 1
                if (-not $line) { throw "No debugger label for Game.Add.$name" }
                $lua = $lua.Replace("`"$($name.ToUpperInvariant())`"", "`"$($line.Split(':')[2])`"")
            }
            [IO.File]::WriteAllText("$project/mesen-labels.lua", $lua)
            Test-Rom 'mesen-labels.lua'
        }
        Test-Labels @()
        Test-Labels @('-p:SnesCode=MultiBank')
        Test-Labels @('-p:SnesCartridge=HiROM', '-p:SnesCode=MultiBank')
        Remove-Item -LiteralPath mesen-labels.lua
        Write-Host 'Debugger labels: Mesen loads SnesGame.mlb, stops at a method by name and reads parameters and static fields by name, LoROM, multi-bank and HiROM.'
    }
    Section 'integers' {
        [IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$PSScriptRoot\Compiler\Integers.cs.txt"))
        Copy-Item "$PSScriptRoot\Compiler\integers.lua" integers.lua
        Build-Rom
        Test-Rom 'integers.lua'
        & $dotnet build SnesGame.csproj -p:SnesCartridge=LoROM-FastROM -nodeReuse:false --nologo
        if ($LASTEXITCODE) { throw 'FastROM build failed' }
        $fastRom = [IO.File]::ReadAllBytes("$project\bin\Debug\net10.0\SnesGame.sfc")
        if ($fastRom[0x7fd5] -ne 0x30) { throw 'Expected a FastROM LoROM header' }
        Test-Rom 'integers.lua'
        [IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$PSScriptRoot\Compiler\RamArrays.cs.txt"))
        Copy-Item "$PSScriptRoot\Compiler\ram-arrays.lua" ram-arrays.lua
        Build-Rom
        Test-Rom 'ram-arrays.lua'
        Write-Host '32-bit integers, division, arrays, static fields, virtual calls and allocations verified.'
    }
    Section 'structs' {
        [IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$PSScriptRoot\Compiler\Structs.cs.txt"))
        Copy-Item "$PSScriptRoot\Shared\success-marker.lua" success-marker.lua
        Build-Rom
        Test-Rom 'success-marker.lua'
        # A two-dimensional array of structs is refused where it is created.
        [IO.File]::WriteAllText("$project\Game.cs", "struct Spot { public int X; }`nclass Game`n{`n    static void Main() { var spots = new Spot[2, 2]; spots[0, 0].X = 1; }`n}`n")
        $diagnostic = & $dotnet build SnesGame.csproj -nodeReuse:false --nologo
        if ($LASTEXITCODE -eq 0 -or ($diagnostic -join ' ') -notmatch 'Game\.cs\(4,\d+\): error SNES012: Two-dimensional array of structs not available on the Super NES: Spot\[,\]') {
            throw "Expected diagnostic SNES012 on line 4 of Game.cs.`n$($diagnostic -join "`n")"
        }
        Write-Host 'Structs: copies, parameters, results, static and object fields, nested structs, struct arrays, methods, operators and refusal of 2D struct arrays verified.'
    }

    Section 'fixed-list' {
        [IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$PSScriptRoot\Compiler\FixedList.cs.txt"))
        Copy-Item "$PSScriptRoot\Shared\success-marker.lua" success-marker.lua
        Build-Rom
        Test-Rom 'success-marker.lua'
        # An index equal to Count stops the game: right after a call that lowered Count, then on a list of int.
        $fault = [IO.File]::ReadAllText("$PSScriptRoot\Compiler\FixedListFault.cs.txt")
        Copy-Item "$PSScriptRoot\Shared\fault-marker.lua" fault-marker.lua
        foreach ($access in 'shots[k].X += 1;', 'var ids = new FixedList<int>(2); ids.Add(1); int beyond = ids[ids.Count];') {
            [IO.File]::WriteAllText("$project\Game.cs", $fault.Replace('shots[k].X += 1; // fault', $access))
            Build-Rom
            Test-Rom 'fault-marker.lua'
        }
        # List<T> is refused with a pointer to FixedList<T>.
        [IO.File]::WriteAllText("$project\Game.cs", "using System.Collections.Generic;`nclass Game`n{`n    static void Main() { var items = new List<int>(); items.Add(1); }`n}`n")
        $diagnostic = & $dotnet build SnesGame.csproj -nodeReuse:false --nologo
        if ($LASTEXITCODE -eq 0 -or ($diagnostic -join ' ') -notmatch 'error SNES012: Type not available on the Super NES: List<int>\. Use FixedList<int>') {
            throw "Expected diagnostic SNES012 with FixedList<int>.`n$($diagnostic -join "`n")"
        }
        Write-Host 'FixedList: lists of structs, objects, int, bool and byte, Add, RemoveAt, RemoveAtSwapBack, Clear, ref elements and index checks verified.'
    }
    Section 'tilemap' {
        [IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$PSScriptRoot\Graphics\Tilemap.cs.txt"))
        Copy-Item "$PSScriptRoot\Graphics\tilemap.lua" tilemap.lua
        Build-Rom
        Test-Rom 'tilemap.lua'
    }
    Section 'text' {
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Graphics/TextNumber.cs.txt"))
        Copy-Item "$PSScriptRoot/Graphics/text-number.lua" .
        Build-Rom
        Test-Rom 'text-number.lua'
        Copy-Item "$PSScriptRoot/Graphics/window-font.png","$PSScriptRoot/Graphics/text-window.lua" .
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Graphics/TextWindow.cs.txt"))
        Build-Rom
        Test-Rom 'text-window.lua'
    }
    Section 'bus-access' {
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Hardware/BusAccess.cs.txt"))
        Copy-Item "$PSScriptRoot/Hardware/bus-access.lua" .
        Build-Rom
        Test-Rom 'bus-access.lua'
    }
    Section 'msu1' {
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Hardware/Msu1.cs.txt"))
        Build-Rom
        $msuLua = [IO.File]::ReadAllText("$PSScriptRoot/Hardware/msu1.lua")
        & "$PSScriptRoot/Hardware/Msu1Files.ps1" -Folder "$project/bin/Debug/net10.0" -Name SnesGame
        [IO.File]::WriteAllText("$project/msu1.lua", $msuLua.Replace('local present = PRESENT', 'local present = true'))
        Test-Rom 'msu1.lua'
        Remove-Item -LiteralPath "$project/bin/Debug/net10.0/SnesGame.msu", "$project/bin/Debug/net10.0/SnesGame-1.pcm", "$project/bin/Debug/net10.0/SnesGame-3.pcm"
        [IO.File]::WriteAllText("$project/msu1.lua", $msuLua.Replace('local present = PRESENT', 'local present = false'))
        Test-Rom 'msu1.lua'
    }
    Section 'memory-view' {
        Copy-Item "$PSScriptRoot/Storage/memory-view.bin" Resources/
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Storage/MemoryView.cs.txt"))
        Build-Rom
        Test-Rom 'success-marker.lua'
        Remove-Item -LiteralPath Resources/memory-view.bin
    }
    Section 'sram' {
        & "$PSScriptRoot/Storage/TestSram.ps1" -Mesen $Mesen -Project $project
    }
    Section 'text' {
        Copy-Item "$PSScriptRoot/Graphics/latin.charset" font.charset
        Copy-Item "$PSScriptRoot/Graphics/latin-font.png","$PSScriptRoot/Graphics/latin-window.lua" .
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Graphics/LatinWindow.cs.txt"))
        Build-Rom
        Test-Rom 'latin-window.lua'
        Copy-Item "$PSScriptRoot/Graphics/story.messages.json" "$project/Dialogues"
        Copy-Item "$PSScriptRoot/Graphics/message-catalog.lua" .
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Graphics/MessageCatalog.cs.txt"))
        Build-Rom
        Test-Rom 'message-catalog.lua'
        Copy-Item "$PSScriptRoot/Graphics/progressive-text.lua" .
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Graphics/ProgressiveText.cs.txt"))
        Build-Rom
        Test-Rom 'progressive-text.lua'
        Copy-Item "$PSScriptRoot/Graphics/choice.messages.json" "$project/Dialogues"
        Copy-Item "$PSScriptRoot/Graphics/latin-bold.png","$PSScriptRoot/Graphics/dialogue-choice.lua" .
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Graphics/DialogueChoice.cs.txt"))
        Build-Rom
        Test-Rom 'dialogue-choice.lua'
        Remove-Item -LiteralPath "$project/font.charset"
    }
    Section 'screen-fade' {
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Graphics/ScreenFade.cs.txt"))
        Copy-Item "$PSScriptRoot/Graphics/screen-fade.lua" .
        Build-Rom
        Test-Rom 'screen-fade.lua'
    }
    Section 'color-math' {
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Graphics/ColorMath.cs.txt"))
        Copy-Item "$PSScriptRoot/Graphics/color-math.lua" .
        Build-Rom
        Test-Rom 'color-math.lua'
        & $dotnet build SnesGame.csproj -p:SnesCode=MultiBank -nodeReuse:false --nologo
        if ($LASTEXITCODE) { throw 'Multi-bank color math build failed' }
        Test-Rom 'color-math.lua'
        Write-Host 'Color math and windows: blend, average, tint, masks inside and outside, limited color math and darkening verified on the picture, single and multi-bank.'
    }
    Section 'raster-effect' {
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Graphics/RasterEffect.cs.txt"))
        Copy-Item "$PSScriptRoot/Graphics/raster-effect.lua" .
        Build-Rom
        Test-Rom 'raster-effect.lua'
        & $dotnet build SnesGame.csproj -p:SnesCode=MultiBank -nodeReuse:false --nologo
        if ($LASTEXITCODE) { throw 'Multi-bank raster effect build failed' }
        Test-Rom 'raster-effect.lua'
        Write-Host 'Raster effects: gradient, scroll bands, waves, disc and band windows, custom table and channels verified line by line, single and multi-bank.'
    }
    Section 'ownership' {
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Graphics/Ownership.cs.txt"))
        Copy-Item "$PSScriptRoot/Graphics/ownership.lua" .
        Build-Rom
        Test-Rom 'ownership.lua'
        # The same ROM built for diagnostics must stop at the first overlap.
        & $dotnet build SnesGame.csproj -p:SnesDiagnostics=true -nodeReuse:false --nologo
        if ($LASTEXITCODE) { throw 'Diagnostic ownership build failed' }
        Test-Rom 'ownership.lua'
        Write-Host 'Ownership: game HDMA next to an SDK effect and the transfer queue, overlaps of channels, sprite slots and video memory reported, safety stop in a diagnostic build.'
    }
    Section 'game-math' {
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Gameplay/GameMath.cs.txt"))
        Copy-Item "$PSScriptRoot/Gameplay/game-math.lua" .
        Build-Rom
        Test-Rom 'game-math.lua'
        & $dotnet build SnesGame.csproj -p:SnesCode=MultiBank -nodeReuse:false --nologo
        if ($LASTEXITCODE) { throw 'Multi-bank game math build failed' }
        Test-Rom 'game-math.lua'
        Write-Host 'GameMath: angle, distance, square root and speeds compared with exact references in 256 directions, at four scales and at the bounds, single and multi-bank.'
    }
    Section 'game-clock' {
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Gameplay/GameClock.cs.txt"))
        Copy-Item "$PSScriptRoot/Gameplay/game-clock.lua" .
        foreach ($region in 'NTSC', 'PAL') {
            & $dotnet build SnesGame.csproj -p:SnesRegion=$region -nodeReuse:false --nologo
            if ($LASTEXITCODE) { throw "GameClock $region build failed" }
            Test-Rom 'game-clock.lua'
        }
        Write-Host 'GameClock: 3 seconds last 180 logic steps in PAL and NTSC, missed frame caught up once, speeds converted for 50 Hz.'
    }
    Section 'input' {
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Gameplay/ButtonRepeat.cs.txt"))
        Copy-Item "$PSScriptRoot/Gameplay/button-repeat.lua" .
        Build-Rom
        Test-Rom 'button-repeat.lua'
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Gameplay/InputActions.cs.txt"))
        Copy-Item "$PSScriptRoot/Gameplay/input-actions.lua" .
        Build-Rom
        Test-Rom 'input-actions.lua'
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Gameplay/Multitap.cs.txt"))
        Build-Rom
        $multitapLua = [IO.File]::ReadAllText("$PSScriptRoot/Gameplay/multitap.lua")
        foreach ($device in 'Multitap', 'SnesController') {
            [IO.File]::WriteAllText("$project/multitap.lua", $multitapLua.Replace('local multitap = MULTITAP', "local multitap = $(($device -eq 'Multitap').ToString().ToLower())"))
            $p = Start-Process -FilePath $Mesen -WorkingDirectory $project -WindowStyle Hidden -Wait -PassThru -ArgumentList "--testRunner --timeout=12 --Snes.Port1.Type=SnesController --Snes.Port2.Type=$device bin/Debug/net10.0/SnesGame.sfc multitap.lua"
            if ($p.ExitCode -ne 0) { throw "Mesen: code $($p.ExitCode) (multitap.lua, $device)" }
        }
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Gameplay/SnesMouse.cs.txt"))
        Copy-Item "$PSScriptRoot/Gameplay/snes-mouse.lua" .
        Build-Rom
        Test-Rom 'snes-mouse.lua'
    }
    Section 'gameplay' {
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Gameplay/Camera2D.cs.txt"))
        Copy-Item "$PSScriptRoot/Gameplay/camera2d.lua" .
        Build-Rom
        Test-Rom 'camera2d.lua'
        [IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$PSScriptRoot\Gameplay\ActiveArea.cs.txt"))
        Build-Rom
        Test-Rom 'success-marker.lua'
        [IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$PSScriptRoot\Gameplay\GameRandom.cs.txt"))
        Build-Rom
        Test-Rom 'success-marker.lua'
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Gameplay/IndexPool.cs.txt"))
        Build-Rom
        Test-Rom 'success-marker.lua'
        [IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$PSScriptRoot\Gameplay\CollisionGroup.cs.txt"))
        Build-Rom
        Test-Rom 'success-marker.lua'
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Gameplay/CollisionGrid.cs.txt"))
        Copy-Item "$PSScriptRoot/Gameplay/CollisionGrid.ldtk" .
        Build-Rom
        Test-Rom 'success-marker.lua'
        # 128 columns put row 256 (bytes) or row 128 (words) in the next LoROM bank.
        $pathLayers = foreach ($value in 1, 256) {
            $pathCells = [int[]]::new(128 * 258)
            $boundaryRow = if ($value -eq 1) { 256 } else { 128 }
            $pathCells[$boundaryRow * 128 + 1] = $value
            @{ __identifier = "Cells$value"; __type = 'IntGrid'; __gridSize = 8
               __cWid = 128; __cHei = 258; intGridCsv = $pathCells }
        }
        $pathMap = @{ levels = @(@{ identifier = 'Room'; layerInstances = $pathLayers }) }
        [IO.File]::WriteAllText("$project/BankedPath.ldtk", ($pathMap | ConvertTo-Json -Depth 7 -Compress))
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Gameplay/SpecializedCollisions.cs.txt"))
        Build-Rom
        Test-Rom 'success-marker.lua'
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Gameplay/Slopes.cs.txt"))
        Build-Rom
        Test-Rom 'success-marker.lua'
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Gameplay/Subpixel.cs.txt"))
        Build-Rom
        Test-Rom 'success-marker.lua'
    }
    Section 'sprites' {
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Graphics/SpriteLoad.cs.txt"))
        $monitor = [IO.File]::ReadAllText("$root/Tools/Mesen/SpriteLoad.lua")
        $checks = [IO.File]::ReadAllText("$PSScriptRoot/Graphics/sprite-load.lua")
        [IO.File]::WriteAllText("$project/sprite-load.lua", $monitor + [Environment]::NewLine + $checks)
        Build-Rom
        Test-Rom 'sprite-load.lua'
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Graphics/VideoScene.cs.txt"))
        Copy-Item "$PSScriptRoot/Graphics/video-scene.lua" .
        Build-Rom
        Test-Rom 'video-scene.lua'
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Graphics/SpriteTileMemory.cs.txt"))
        Build-Rom
        Test-Rom 'success-marker.lua'
        [IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$PSScriptRoot\Graphics\SpriteFrames.cs.txt"))
        Build-Rom
        Test-Rom 'success-marker.lua'
        # The multi-bank calling convention pushes a three-byte return address.
        & $dotnet build SnesGame.csproj -p:SnesCode=MultiBank -nodeReuse:false --nologo
        if ($LASTEXITCODE) { throw 'Multi-bank sprite range build failed' }
        Test-Rom 'success-marker.lua'
    }
    Section 'ldtk' {
        [IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$PSScriptRoot\LDtk\LdtkFields.cs.txt"))
        Copy-Item "$PSScriptRoot\LDtk\LdtkFields.ldtk" Fixture.ldtk
        Copy-Item "$PSScriptRoot\LDtk\LdtkTiles.ldtk" Tiles.ldtk
        Copy-Item "$PSScriptRoot\LDtk\SparseAtlas.png" Resources
        Copy-Item "$PSScriptRoot\LDtk\ldtk-fields.lua" ldtk-fields.lua
        Build-Rom
        Test-Rom 'ldtk-fields.lua'
        Copy-Item "$PSScriptRoot/LDtk/Composition.json" Composition.ldtk
        Copy-Item "$PSScriptRoot/LDtk/ComposeBase.png","$PSScriptRoot/LDtk/ComposeTop.png" Resources
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/LDtk/Composition.cs.txt"))
        Copy-Item "$PSScriptRoot/LDtk/composition.lua" .
        Build-Rom
        Test-Rom 'composition.lua'
        Copy-Item "$PSScriptRoot/LDtk/PaletteOchre.png","$PSScriptRoot/LDtk/PaletteBlue.png" Resources
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/LDtk/PaletteGroup.cs.txt"))
        Copy-Item "$PSScriptRoot/LDtk/palette-group.lua" .
        Build-Rom
        Test-Rom 'palette-group.lua'
        & "$PSScriptRoot/LDtk/PaletteDiagnostics.ps1" SnesGame.csproj
        Copy-Item "$PSScriptRoot/LDtk/TiledCompare.ldtk","$PSScriptRoot/LDtk/TiledCompare.tmj","$PSScriptRoot/LDtk/tiled.lua" .
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/LDtk/Tiled.cs.txt"))
        Build-Rom
        Test-Rom 'tiled.lua'
        & "$PSScriptRoot/LDtk/TiledDiagnostics.ps1" SnesGame.csproj

        [IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$PSScriptRoot\LDtk\WideCells.cs.txt"))
        Copy-Item "$PSScriptRoot\LDtk\WideCells.ldtk","$PSScriptRoot\LDtk\wide-cells.lua" .
        Copy-Item "$PSScriptRoot\LDtk\WideCells.png" Resources
        Build-Rom
        Test-Rom 'wide-cells.lua'
        [IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$PSScriptRoot\LDtk\Stream.cs.txt"))
        Copy-Item "$PSScriptRoot\LDtk\Stream.ldtk","$PSScriptRoot\LDtk\stream.lua" .
        Build-Rom
        Test-Rom 'stream.lua'
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Gameplay/EditableTilemap.cs.txt"))
        Copy-Item "$PSScriptRoot/Gameplay/editable-tilemap.lua" .
        Build-Rom
        Test-Rom 'editable-tilemap.lua'
        Write-Host 'EditableTilemap: scroll, redraw and independent edits verified in VRAM.'
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/LDtk/Map2D.cs.txt"))
        foreach ($cellSize in 8,16) {
            & "$PSScriptRoot/LDtk/Map2D.ps1" -Path "$project/Map2D.ldtk" -Size $cellSize
            $probe = [IO.File]::ReadAllText("$PSScriptRoot/LDtk/map-2d.lua").Replace('TILE_SIZE', [string]$cellSize)
            [IO.File]::WriteAllText("$project/map-2d.lua", $probe)
            Build-Rom
            Test-Rom 'map-2d.lua'
        }
    }
    Section 'audio' {
        New-Item -ItemType Directory -Path "$work/Tools" | Out-Null
        Copy-Item -LiteralPath "$root/Tools/Asar" -Destination "$work/Tools" -Recurse
        New-Item -ItemType Directory Sounds | Out-Null
        Copy-Item "$root\Examples\TheCrossing\Audio\impact.wav" Sounds
        [IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$PSScriptRoot\Audio\AudioWav.cs.txt"))
        Copy-Item "$PSScriptRoot\Audio\audio-wav.lua" audio-wav.lua
        Build-Rom
        Test-Rom 'audio-wav.lua'
        Copy-Item "$PSScriptRoot\Audio\Chord.mid" Sounds
        [IO.File]::WriteAllText("$project\Game.cs", [IO.File]::ReadAllText("$PSScriptRoot\Audio\MusicChord.cs.txt"))
        Copy-Item "$PSScriptRoot\Audio\music-chord.lua" music-chord.lua
        Build-Rom
        Test-Rom 'music-chord.lua'
        Copy-Item Sounds/impact.wav Sounds/jump.wav
        Copy-Item Sounds/impact.wav Sounds/shot.wav
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Audio/SoundEffects.cs.txt"))
        Copy-Item "$PSScriptRoot/Audio/sound-effects.lua" .
        Build-Rom
        Test-Rom 'sound-effects.lua'
        Copy-Item Sounds/impact.wav Sounds/coin.wav
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Audio/TwoEffects.cs.txt"))
        foreach ($voices in 1,2) {
            & $dotnet build SnesGame.csproj "-p:SnesSoundEffectVoices=$voices" -nodeReuse:false --nologo
            if ($LASTEXITCODE) { throw "Sound effect build failed ($voices voices)" }
            [IO.File]::WriteAllText("$project/two-effects.lua", "local voices=$voices" + [Environment]::NewLine + [IO.File]::ReadAllText("$PSScriptRoot/Audio/two-effects.lua"))
            Test-Rom 'two-effects.lua'
        }
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Audio/Panning.cs.txt"))
        Copy-Item "$PSScriptRoot/Audio/panning.lua" .
        & $dotnet build SnesGame.csproj -p:SnesSoundEffectVoices=2 -nodeReuse:false --nologo
        if ($LASTEXITCODE) { throw 'Stereo panning ROM build failed' }
        Test-Rom 'panning.lua'
        Copy-Item "$PSScriptRoot/Audio/envelope-tone.wav" Sounds
        Copy-Item "$PSScriptRoot/Audio/envelope.lua" .
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Audio/Envelope.cs.txt"))
        & $dotnet build SnesGame.csproj -p:SnesRegion=PAL -nodeReuse:false --nologo
        if ($LASTEXITCODE) { throw 'Envelope ROM build failed' }
        Test-Rom 'envelope.lua'
        & "$PSScriptRoot/Audio/WavLoop.ps1" SnesGame.csproj
        Copy-Item "$PSScriptRoot/Audio/wav-loop.lua" .
        Test-Rom 'wav-loop.lua'
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Audio/GroupVolume.cs.txt"))
        Copy-Item "$PSScriptRoot/Audio/group-volume.lua" .
        $audioBuild = & $dotnet build SnesGame.csproj -p:SnesRegion=PAL -nodeReuse:false --nologo
        if ($LASTEXITCODE) { throw ($audioBuild -join [Environment]::NewLine) }
        $report = @($audioBuild | Select-String 'Audio RAM: (\d+)/65536 bytes allocated, (\d+) free')
        if ($report.Count -ne 1) { throw 'Expected one audio RAM budget' }
        $numbers = $report[0].Matches[0].Groups
        if ([int]$numbers[1].Value + [int]$numbers[2].Value -ne 65536) { throw 'Incorrect audio RAM total' }
        Test-Rom 'group-volume.lua'
        # Echo: 64 ms reserve 8 KB at the top of the audio RAM, cleared before use, samples untouched.
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Audio/Echo.cs.txt"))
        Copy-Item "$PSScriptRoot/Audio/echo.lua" .
        $echoBuild = & $dotnet build SnesGame.csproj -nodeReuse:false --nologo
        if ($LASTEXITCODE) { throw ($echoBuild -join [Environment]::NewLine) }
        $echoReport = @($echoBuild | Select-String 'Audio RAM: (\d+)/65536 bytes allocated, (\d+) free .*SDK echo buffer 8192 for 64 ms, alignment 192')
        if ($echoReport.Count -ne 1) { throw "Expected the echo in the audio RAM budget.`n$($echoBuild -join "`n")" }
        $numbers = $echoReport[0].Matches[0].Groups
        if ([int]$numbers[1].Value + [int]$numbers[2].Value -ne 65536) { throw 'Incorrect audio RAM total with echo' }
        Test-Rom 'echo.lua'
        # The delay sizes the reserved memory: it must be a constant.
        [IO.File]::WriteAllText("$project/Game.cs", "using SuperNes;`nclass Game`n{`n    static void Main() { Audio.Initialize(); int delay = Bus.Read8(0); Audio.EnableEcho(delay); }`n}`n")
        $diagnostic = & $dotnet build SnesGame.csproj -nodeReuse:false --nologo
        if ($LASTEXITCODE -eq 0 -or ($diagnostic -join ' ') -notmatch 'Game\.cs\(4,\d+\): error SNES002: Audio\.EnableEcho needs a constant delay from 1 to 240 ms') {
            throw "Expected diagnostic SNES002 on line 4 of Game.cs.`n$($diagnostic -join "`n")"
        }
        foreach ($room in 'A','B') {
            Copy-Item "$PSScriptRoot/Audio/scene-$($room.ToLowerInvariant()).wav" "Sounds/$room.wav"
            Copy-Item "$PSScriptRoot/Audio/Chord.mid" "Sounds/$room.mid"
            ConvertTo-Json -InputObject @("$room.wav") -Compress | Set-Content "Sounds/$room.audio.json"
            ConvertTo-Json -InputObject @(@{ Wave="$room.wav"; Root=60 }) -Compress | Set-Content "Sounds/$room.bank.json"
        }
        Copy-Item "$PSScriptRoot/Audio/scene-banks.lua" .
        [IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$PSScriptRoot/Audio/SceneBanks.cs.txt"))
        & $dotnet build SnesGame.csproj -p:SnesRegion=PAL -nodeReuse:false --nologo
        if ($LASTEXITCODE) { throw 'Scene bank ROM build failed' }
        # The budget report counts every part of the cartridge and keeps the fullest audio bank.
        $budget = Get-Content 'obj/Debug/net10.0/snes-budget.json' -Raw | ConvertFrom-Json
        $parts = $budget.rom.parts
        $partsSum = $parts.code + $parts.graphics + $parts.levels + $parts.audio + $parts.text + $parts.other
        if ($budget.version -ne 1 -or $budget.region -ne 'PAL' -or $budget.rom.used -ne $partsSum -or $parts.code -le 0 -or $parts.audio -le 0 `
            -or $budget.rom.size -ne (Get-Item 'bin/Debug/net10.0/SnesGame.sfc').Length -or $budget.audio.banks -lt 3 `
            -or $budget.audio.used -gt 65536 -or $budget.variables.used -le 0 -or $budget.variables.used -gt $budget.variables.limit `
            -or $budget.stack.used -le 0 -or $budget.stack.used -gt $budget.stack.limit) {
            throw "Inconsistent budget report.`n$(Get-Content 'obj/Debug/net10.0/snes-budget.json' -Raw)"
        }
        Test-Rom 'scene-banks.lua'
    }
    Section 'diagnostics' {
        [IO.File]::WriteAllText("$project\Game.cs", 'class Game { static void Main() => System.Console.WriteLine("PC"); }')
        $diagnostic = & $dotnet build SnesGame.csproj -nodeReuse:false --nologo
        if ($LASTEXITCODE -eq 0 -or ($diagnostic -join ' ') -notmatch 'Game.Main, IL_[0-9A-F]+') {
            throw 'Expected an IL diagnostic for the program outside the profile.'
        }
        if (($diagnostic -join ' ') -notmatch 'Game\.cs\(1,\d+\): error SNES010: \.NET function not available on the Super NES: Console\.WriteLine') {
            throw "Expected diagnostic SNES010 on line 1 of Game.cs.`n$($diagnostic -join "`n")"
        }
        if (($diagnostic -join ' ') -match 'error SNES001') {
            throw 'The located diagnostic must not be repeated as SNES001.'
        }
        # A refused local type is reported where the local is used, not at the call in Main.
        [IO.File]::WriteAllText("$project\Game.cs", "class Game`n{`n    static int x;`n    static void Main() { Move(); }`n    static void Move() { float speed = 1.5f; x = (int)speed; }`n}`n")
        $diagnostic = & $dotnet build SnesGame.csproj -nodeReuse:false --nologo
        if ($LASTEXITCODE -eq 0 -or ($diagnostic -join ' ') -notmatch 'Game\.cs\(5,\d+\): error SNES011: Type not available on the Super NES: float \(Game\.Move') {
            throw "Expected diagnostic SNES011 on line 5 of Game.cs.`n$($diagnostic -join "`n")"
        }
        Write-Host 'Instruction outside the profile refused at its C# line, with its error code, method and IL position.'
    }
    if ($filter -and -not $script:ran) { throw "No test section matches '$($filter -join ' ')'. Sections: $($script:sections -join ', ')" }
    $success = $true
}
finally {
    foreach ($name in $savedEnvironment.Keys) {
        if ($null -eq $savedEnvironment[$name]) {
            Remove-Item -LiteralPath "Env:$name" -ErrorAction SilentlyContinue
        } else {
            [Environment]::SetEnvironmentVariable($name, $savedEnvironment[$name], 'Process')
        }
    }
    Pop-Location
    if ($success -and (Split-Path $work -Parent) -eq ([IO.Path]::GetTempPath().TrimEnd('\'))) {
        Remove-Item -LiteralPath $work -Recurse -Force
    } else { Write-Host "Diagnostic copy: $work" }
}


