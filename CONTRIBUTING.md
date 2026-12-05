# Contributing to Claude Auto Continue

Thanks for helping! Bug reports, translation fixes and pull requests are all welcome.

## Build

Requirements: Windows 10/11 (x64) and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
.\windows\build-exe.ps1
```

The executable is written to `bin\Release\net10.0-windows\win-x64\publish\ClaudeAutoContinue.exe`. The `windows\` folder must stay next to it.

## Translations

All UI text lives in `Lang\`:

- `Lang\en.txt` is the master list of keys (`key=text`, `\n` = new line, `{0}`/`{1}` = inserted values).
- `Lang\src\<code>.pos` holds one translation per line **in the same order as `en.txt`**. `Lang\<code>.txt` is generated from it.
- `Lang\pt-BR.txt` only contains the differences from `pt` (missing keys fall back to `pt`, then to English).

After editing a `.pos` file run:

```bash
python Lang/src/build.py
```

It checks the line count and that the `{0}`/`{1}` placeholders match English, then regenerates the `.txt` files. CI fails if the generated files are out of date.

**Adding UI text:** give the XAML element a `Uid="your.key"` (or call `Loc.T("your.key")` from code), add the key to `Lang\en.txt`, and add it at the same position in every `.pos`.

**Adding a language:** create `Lang\src\<code>.pos`, run the build script, and add the language to `SupportedLanguages` in `MainWindow.Language.cs`.

## Pull requests

- Keep changes focused and describe how you tested them.
- Don't commit build output (`bin/`, `obj/`, `publish/`).
- Please don't include private data (conversations, paths with your user name) in logs or screenshots.

## Reporting a problem

Use the issue templates. For detection problems, include your Claude Desktop version and the last lines of `%USERPROFILE%\.cache\claude-ac\resume-watcher.log`.

## Maintainers: publishing

`tools\publish-github.ps1 -Author "Your Name"` creates the repository (with the GitHub CLI, if installed), pushes the code and, with `-Release`, tags the version so the Release workflow builds and attaches the `.zip`.
