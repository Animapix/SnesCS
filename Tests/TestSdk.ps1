# Runs every section, or only those whose name contains one of the words of -Only,
# for example -Only "labels sprites". Each section prints its duration.
# A full run starts the sections in parallel; -Serial runs them one after another.
# -Exact matches whole section names only.
param([Parameter(Mandatory=$true)][string]$Mesen, [string]$Only = '', [switch]$Serial, [switch]$Exact)
$ErrorActionPreference = 'Stop'
$filter = @($Only -split '[\s,;]+' | Where-Object { $_ })
$script:sections = @()
$script:ran = 0
function Section([string]$name, [string]$file) {
    if ($script:sections -notcontains $name) { $script:sections += $name }
    if ($filter -and -not ($filter | Where-Object { if ($Exact) { $name -eq $_ } else { $name -like "*$_*" } })) { return }
    $script:ran++
    $watch = [Diagnostics.Stopwatch]::StartNew()
    # Dot-sourced: the section shares the variables and functions of the script.
    . $file
    Write-Host ("[{0}] {1:F1} s" -f $name, $watch.Elapsed.TotalSeconds)
}
$tests = $PSScriptRoot
$root = Split-Path $PSScriptRoot
$dotnet = (Get-Command dotnet.exe).Source
$Mesen = (Resolve-Path -LiteralPath $Mesen).ProviderPath
if (-not $filter -and -not $Serial) {
    # Full run: each section runs in its own copy of this script, with its own work folder,
    # several at a time. The longest sections start first.
    $names = @(Get-ChildItem -LiteralPath "$PSScriptRoot/Sections" -Filter *.ps1 | ForEach-Object BaseName)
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
    # One file per section in Tests/Sections. A filtered run that matches several sections
    # runs them in this order, in the same project folder.
    $order = 'resources','players','mode7','packed-vram','unpack','transfer-queue','dynamic-sprites','labels','integers','structs','fixed-list','tilemap','text','bus-access','msu1','memory-view','sram','screen-fade','color-math','raster-effect','ownership','game-math','game-clock','input','gameplay','sprites','ldtk','audio','diagnostics'
    $files = @(Get-ChildItem -LiteralPath "$tests/Sections" -Filter *.ps1 | ForEach-Object BaseName)
    foreach ($name in @($order | Where-Object { $files -contains $_ }) + @($files | Where-Object { $order -notcontains $_ } | Sort-Object)) {
        Section $name "$tests/Sections/$name.ps1"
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


