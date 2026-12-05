## What does this change?

## How was it tested?
<!-- e.g. built with windows\build-exe.ps1 and tried the Monitoring / Auto Write tabs -->

## Checklist
- [ ] It builds (`dotnet publish ClaudeAutoContinue.csproj -c Release -r win-x64`)
- [ ] If I added or changed UI text: new keys are in `Lang/en.txt` (and the other languages, or they fall back to English)
- [ ] If I touched `Lang/src/*.pos`: I ran `python Lang/src/build.py`
