![RAM Reclaim for Windows x64. See what’s using your RAM. Choose what to stop. Example memory usage by apps, workloads and system.](docs/images/ram-reclaim.png)

# RAM Reclaim

RAM Reclaim puts desktop apps, background processes, Windows services and virtual workloads in one window. It explains what an item does and what you might interrupt by closing it. You choose what to keep, then review the proposed actions before confirming.

[Get started](#get-started) · [User guide](docs/guide.md) · [Troubleshooting](SUPPORT.md) · [Contribute](CONTRIBUTING.md) · [Security](SECURITY.md) · [MIT license](LICENSE)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/workloads-dark.png">
  <img src="docs/images/workloads-light.png" alt="Workloads tab with Test workstation marked for review, two other Hyper-V guests kept, and a description of what shutdown would interrupt." width="900">
</picture>

*Example inventory, not a benchmark. [Light view](docs/images/workloads-light.png) · [Dark view](docs/images/workloads-dark.png)*

## What the numbers mean

Suppose you’ve finished testing a virtual machine but still need your build server. Select **Test workstation** to read the shutdown advice. Clear its **Keep** box, leave the group row checked and choose **Review and stop (1)**. Check that only the test machine is listed. You can cancel there.

| Tab | What you can review | How to read the RAM figure |
| --- | --- | --- |
| **Workloads** | WSL distributions, Hyper-V guests, Docker Desktop and Strata | WSL distributions share RAM. Hyper-V shows assigned host RAM. Don’t add group totals to individual rows. |
| **Desktop apps** | Close apps or reopen supported ones | Estimates include processes that share an executable. Some may stay running. |
| **Background processes** | Inspect a process, its parent and advice before ending it | Resident memory is a snapshot, not a guarantee of how much will become available. |
| **Services** | Check dependencies and review stops or starts | Several services can share one host process. Its RAM is not a separate cost for each service. |

You can drag headings to reorder columns or resize them, then choose **Reset columns** to restore the layout. If Start, Search or Explorer stops responding, [Refresh Windows interface](docs/guide.md#refresh-the-windows-interface) offers four recovery profiles. Review the targets carefully: broader profiles can interrupt file syncing and Docker workloads.

RAM Reclaim frees memory by closing work you no longer need. It doesn’t flush caches or promise a speed increase.

## Get started

You need **64-bit Windows (x64)**, **.NET Framework 4.8**, **Windows PowerShell 5.1** and an interactive Windows Explorer session. The app requests **administrator access** for Windows management. Workload scripts run with the standard permissions of the signed-in desktop user. You don’t need to install WSL, Hyper-V or Docker just to use the other tabs.

### Run a packaged build

Check [GitHub Releases](https://github.com/Sarakael78/ram-reclaim/releases) for a Windows x64 ZIP. If none is listed, use the source instructions below. GitHub’s automatic **Source code** downloads are not ready-to-run builds.

1. Download the release ZIP and its `.sha256` file. [Compare the checksum](SUPPORT.md#verify-a-download) before running it.
2. Extract the **whole ZIP** into a new local folder you control. Keep the five `.ps1` scripts beside `RAM Reclaim.exe`.
3. Open `RAM Reclaim.exe`. Only approve the Windows prompt if you trust the source and the files. If Windows blocks a file, [check the troubleshooting guide](SUPPORT.md) rather than disabling protection.

### Build from source

1. On GitHub choose **Code → Download ZIP** and extract it, or clone the repository. Use a local folder outside OneDrive.
2. In the folder containing `Build.ps1`, open **Windows PowerShell** as a normal user. Review the source before running it. No Visual Studio or NuGet restore is required.
3. Run these lines in order. The second prints the path to keep for future launches.

```powershell
$app = .\Build.ps1
$app
Start-Process -FilePath $app
```

Each successful build advances the local patch number automatically (for example, `1.4.0` to `1.4.1`). The footer shows the full version, and `build-info.json` records it alongside the executable hash. The same Windows user shares one counter across output folders and Windows and WSL builds. Official packages use the version in `RamReclaim.manifest`, not your local counter.

## Your first review

> [!WARNING]
> Save your work first. Ending a process can lose unsaved changes. Stopping a service can affect its dependants. Shutting down the WSL virtual machine stops **all running distributions**, including any containers using that backend.

1. Open **Desktop apps** and select a familiar app. Read its details before changing anything.
2. Clear **Keep** to mark it. This **saves a choice**, not a command to close the app.
3. Choose **Review and close**. Check every target, including related processes. On filtered tabs, hidden marked items still count. A marked workload group takes precedence over its individual rows.
4. For a dry run, choose **Cancel**, then check **Keep** again. Cancelling does not clear your saved marks. After a confirmed action, read the results and use **Refresh** to check the current state.

## Privacy and local data

- **Settings:** Keep choices, appearance and optional [personal advice](docs/guide.md#add-personal-knowledge) are local files. See [storage and removal](SUPPORT.md#where-are-my-files).
- **Export all tabs** creates a ZIP of four CSV inventories and a summary, including filtered-out rows. It can reveal private names, executable paths, IDs and advice. Don’t attach it to a public issue.
- **Search web** opens a Google search for the selected name and its Windows context. **Copy research prompt** puts unknown names and your knowledge file path on the clipboard, not into an online assistant. Review the text before pasting it anywhere.

## Help and contributions

[Report a bug or suggest a feature](https://github.com/Sarakael78/ram-reclaim/issues/new/choose) with a small, anonymized example. For sensitive issues, follow the [security policy](SECURITY.md) instead. See [Contributing](CONTRIBUTING.md) for tests, source layout and review expectations.

## License

[MIT](LICENSE) © 2026 RAM Reclaim contributors. The app icon was created with generative AI.
