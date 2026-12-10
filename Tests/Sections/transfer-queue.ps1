# Test section 'transfer-queue'. Tests/TestSdk.ps1 dot-sources this file in the game project folder:
# $project, $root, $tests, $dotnet, $work, Build-Rom and Test-Rom come from the runner.
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Graphics/TransferQueue.cs.txt"))
Copy-Item "$tests/Graphics/transfer-queue.lua" .
Build-Rom
Test-Rom 'transfer-queue.lua'
Remove-Item -LiteralPath transfer-queue.lua
Write-Host 'Transfer queue: refusals, capacity, budget per frame, order, palette and PNG tiles verified, DMA within vertical blank.'
