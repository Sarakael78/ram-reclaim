# Support

[Setup](README.md#get-started) · [Inventories and personal advice](docs/guide.md) · [Security concerns](SECURITY.md)

## Verify a download

In the download folder, open Windows PowerShell. Substitute the actual release ZIP name below. The `.sha256` file should be beside the ZIP.

```powershell
$zip = 'RAM-Reclaim-1.4.0-win-x64.zip'
$expected = ((Get-Content -LiteralPath "$zip.sha256" -Raw) -split '\s+')[0]
(Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -eq $expected
```

**False**, a missing checksum or an error? Stop and check the release and file names. A match checks the file against that release’s checksum. It is not a publisher signature. The provided build script does not sign the app.

## Common problems

| Symptom | What to check |
| --- | --- |
| `Build.ps1` isn’t found | Extract the ZIP first. Open Windows PowerShell in the directory containing the script, not the parent folder. |
| A script or executable is blocked | Read the warning. Check the source, download integrity and your organization’s policy. Do not turn off security tools or relax system-wide script policy. If you cannot verify the files, do not run them. |
| Build location rejected | Use a local fixed drive outside OneDrive, not a network path. Specify a fresh output folder with `-OutputDirectory` if needed. |
| Workloads unavailable | Keep all five scripts with the matching executable. Use a normal Explorer desktop. Check provider installation, access and PowerShell restrictions. Administrator access in the app does not grant the standard worker Hyper-V rights. |
| A stop is unavailable or the target changed | Refresh and review again. Windows may protect an item, a dependency may be active, or a process may have restarted. Don’t force a stop. |
| A review shows more items than expected | Cancel. Clear filters, check saved marks, group rows and dependants, and restore **Keep** for anything you don’t want to stop. |
| Knowledge won’t reload | Check the [JSON example and limits](docs/guide.md#add-personal-knowledge). The last valid advice remains in use until a successful reload. |

## Where are my files?

- Builds use a new directory under `%LOCALAPPDATA%\RamReclaim\build`. `Build.ps1 -OutputDirectory` selects another destination. Each build includes a `build-info.json` receipt listing input and compiler hashes.
- Settings are in `%LOCALAPPDATA%\RamReclaim`. `close-apps.txt` stores saved choices and reopen paths, `appearance.txt` stores theme choices, `knowledge.json` stores personal advice and `shell-recovery-profiles.txt` stores customized recovery profiles. Local builds keep a separate version counter there.
- Upgrading from an older build that used a custom settings folder? Close both versions. Back up the files in both locations, then copy only your own settings files into the new folder. The app does not import or delete the old files. Review the saved paths and marks before confirming any actions.
- To reset choices, close the app and rename `close-apps.txt` as a backup. To remove the app, close it and delete its extracted or built folder. Remove settings, backups and any exports you saved separately only if you no longer need them. Removing files does not undo a stop or restore unsaved work.

## Still stuck?

[Open an issue](https://github.com/Sarakael78/ram-reclaim/issues/new/choose) with your Windows version, app version from the footer, what you selected and what happened. Replace real names and paths with made-up examples. Do not repeat a destructive operation just to collect evidence.
