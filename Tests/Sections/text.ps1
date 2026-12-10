# Test section 'text'. Tests/TestSdk.ps1 dot-sources this file in the game project folder:
# $project, $root, $tests, $dotnet, $work, Build-Rom and Test-Rom come from the runner.
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Graphics/TextNumber.cs.txt"))
Copy-Item "$tests/Graphics/text-number.lua" .
Build-Rom
Test-Rom 'text-number.lua'
Copy-Item "$tests/Graphics/window-font.png","$tests/Graphics/text-window.lua" .
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Graphics/TextWindow.cs.txt"))
Build-Rom
Test-Rom 'text-window.lua'

Copy-Item "$tests/Graphics/latin.charset" font.charset
Copy-Item "$tests/Graphics/latin-font.png","$tests/Graphics/latin-window.lua" .
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Graphics/LatinWindow.cs.txt"))
Build-Rom
Test-Rom 'latin-window.lua'
Copy-Item "$tests/Graphics/story.messages.json" "$project/Dialogues"
Copy-Item "$tests/Graphics/message-catalog.lua" .
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Graphics/MessageCatalog.cs.txt"))
Build-Rom
Test-Rom 'message-catalog.lua'
Copy-Item "$tests/Graphics/progressive-text.lua" .
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Graphics/ProgressiveText.cs.txt"))
Build-Rom
Test-Rom 'progressive-text.lua'
Copy-Item "$tests/Graphics/choice.messages.json" "$project/Dialogues"
Copy-Item "$tests/Graphics/latin-bold.png","$tests/Graphics/dialogue-choice.lua" .
[IO.File]::WriteAllText("$project/Game.cs", [IO.File]::ReadAllText("$tests/Graphics/DialogueChoice.cs.txt"))
Build-Rom
Test-Rom 'dialogue-choice.lua'
Remove-Item -LiteralPath "$project/font.charset"
