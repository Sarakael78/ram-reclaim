# Contributing to RAM Reclaim

Thanks for helping. Clearer advice, accessibility fixes and documentation are as valuable as code. Please follow the [code of conduct](CODE_OF_CONDUCT.md) and use the [private reporting process](SECURITY.md) for security concerns.

## Start small

- [Check existing issues](https://github.com/Sarakael78/ram-reclaim/issues) before proposing a change. Discuss new providers or changes to what can be stopped before writing code.
- For advice changes, identify the exact process or Windows service, link to primary documentation and explain what stopping it could interrupt. Use fictional examples, not machine exports.
- Branch from **`development`** and target it with your pull request. `main` is for releases. Keep each change focused and describe both behavior and verification. Only contribute material you have the right to share.

## Build and test

Follow the [build requirements](README.md#get-started). From a trusted checkout on Windows, run in Windows PowerShell 5.1 without elevating:

```powershell
.\Test.ps1
```

This parses the PowerShell scripts, builds the application, checks the version and packaged workers and runs `tests/RegressionTests.cs` with temporary settings. It does **not** start the administrator app or operate on real workloads. CI runs the same checks. New app sources and workers must be listed in `Build.ps1`. Keep C# compatible with the .NET Framework compiler and use ASCII or UTF-8 with BOM for PowerShell 5.1 scripts containing non-ASCII text.

Before proposing changes:

- Test review scope, hidden selections, cancellation, protected targets and changes between review and execution where applicable. Preserve standard-user worker boundaries. Add synthetic regression cases for new behavior.
- For UI work, check keyboard navigation, compact layouts and both themes. Use sanitized screenshots. For live integration testing, use disposable machines you control and only test actions you understand.
- State what was **not** tested. Never post credentials, raw exports, personal settings, research prompts, signing keys or compiled executables.

## Build versions

`Build.ps1` uses `RamReclaim.manifest` as the release baseline and stores the last successful build version in `%LOCALAPPDATA%\RamReclaim\build-version.txt`. To start a new release, raise the baseline in the manifest; the next build uses the new baseline when it exceeds the saved version. The build generates matching version metadata without editing tracked files. Local `.\Test.ps1 -Package` builds advance that counter. For official packages use `.\Test.ps1 -Package -ReleaseBaseline` in a clean checkout, just like CI. It packages the first tested build at the manifest version without reading or changing your personal build counter.

## Source layout

- `RamReclaim.cs` contains the entry point, desktop inventory and main window.
- `*Panel.cs` contains the tab views and Windows management integrations. `InventoryPalettes.cs` defines the colour pairs, and `InventoryVisuals.cs` applies them to the inventory controls. The workload provider scripts and `StandardWorkloadProcess.cs` handle workload queries and reviewed operations.
- `*Advice.cs` and `InventoryWebSearch.cs` provide built-in advice and browser lookups. `AdviceKnowledge.cs` loads personal advice, and `AdviceResearchPrompt.cs` prepares the manual research handoff.
- `TabInventoryExport.cs` and `TabExport.cs` create the CSV and ZIP export. `HelpTips.cs` and `ResizablePane.cs` support the shared controls.
- `RamReclaimIcon.png` is the icon artwork. The build embeds the multi-size `RamReclaimIcon.ico` for Windows.

See the [maintainer checklist](docs/maintainers.md) for branch rules and release packaging.
