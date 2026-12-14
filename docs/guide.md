# Using RAM Reclaim

[Back to the overview](../README.md) · [Troubleshooting](../SUPPORT.md)

## Inventories and controls

- **Workloads** shows available WSL, Hyper-V, Docker Desktop and Strata workloads. The header shows available Windows RAM and explains how WSL and Hyper-V report memory. Select a workload to read its impact alongside inventory messages and results. **Review and stop** counts eligible stop actions, with each group stop counted once. Docker Desktop uses its standard Program Files installation. The optional Strata provider looks for `control\bin\strata.cmd` under `%LOCALAPPDATA%\Strata\Desktop`. For a different installation, set the Windows user environment variable `RAM_RECLAIM_STRATA_DESKTOP` to the absolute local path of your trusted Strata Desktop directory, then sign out and back in. The worker runs this CLI when refreshing inventory; never point it at an untrusted folder.
- **Desktop apps** reviews app closures and reopens supported apps previously closed through RAM Reclaim. Available Windows RAM appears above the list, and action feedback appears alongside the selected app details as it becomes available.
- **Background processes** and **Services** explain what an item does, what ending or stopping it can affect and how much RAM it is using. **Technical details** reveals file paths, parent processes or the installed Windows description. The candidate filters show known optional entries that meet the current criteria. **Search web** looks up the selected name in your default browser.
- Clearing **Keep** marks an item for review. Use the review action and read the confirmation before closing, ending or stopping anything. On filtered inventories the review count still includes marked items hidden by the filter.
- Select **Refresh** at the top right of an inventory to update that tab. Drag a column heading to move it, or drag its right edge to resize it. **Reset columns** restores the default order and widths for that table without changing selections or filters. If the columns don't fit, scroll horizontally.
- Hover over controls and grid headings for tooltips. Keyboard focus or **F1** also shows help, and **Escape** dismisses it. Click **Keep** or press **Ctrl+K** in a table to sort by that choice. Drag the horizontal dividers to make room for advice, details or results. The version and export/knowledge feedback appear in the footer.
- **Export all tabs** saves one local ZIP containing the four CSV inventories and a summary. It includes rows hidden by tab filters. The filename and summary use local time. Exports can contain app paths, service names and process IDs.

Choose **Palette…** in the toolbar to select **Mineral Blue / Fjord Slate**, **Warm Stone / Warm Graphite** or **Lilac Grey / Smoky Plum**. The first name in each pair is its light palette, and the second is its dark palette. Use **Dark mode** or **Light mode** to switch immediately within the selected pair. RAM Reclaim saves both preferences in `appearance.txt` alongside its saved Keep choices. It starts with Mineral Blue / Fjord Slate and follows Windows’ app mode until you choose a mode. Windows high-contrast settings take precedence.

The app saves preferences in `%LOCALAPPDATA%\RamReclaim\close-apps.txt`. Build output, saved choices, personal knowledge and exports stay outside Git.

## Ending processes and stopping services

Use **Desktop apps** to close windows normally. To end a process immediately, find it in **Background processes**, clear **Keep**, and choose **Review and end**. Only processes verified to belong to the current account and interactive session are eligible. Windows must also grant terminate access. Higher-impact processes, such as desktop shell processes, aren't included in bulk marking and an individual choice applies only to the reviewed running instance. Critical processes and RAM Reclaim itself cannot be ended from the app. Service hosts must be managed through **Services**, not by ending the host process.

On **Services**, advice such as **Keep** is not a protection setting. **Stop access** reports whether Windows grants stop access and accepts a stop for the current state. A service that is denied stop access or can't accept stops cannot be marked for stop. Windows' access, state and dependencies are checked again before stopping, and Windows makes the final decision.

## Refresh the Windows interface

Choose **Refresh Windows interface…** in the main toolbar. The four profiles use System Health Monitor's defaults:

| Profile | Default scope |
| --- | --- |
| **Light shell refresh** | Input, widgets and phone integration. |
| **Standard shell recovery** | Light targets plus Start, search and shell experience. |
| **Intensive shell recovery** | Standard targets plus Explorer and other desktop helpers. File Explorer windows may close and the taskbar can disappear briefly. |
| **Emergency full recovery** | Intensive targets plus supported sync and Docker apps. Syncing and Docker workloads may be interrupted. |

Choose a profile, adjust its approved targets if needed, and review the exact executable names before confirming. **Save profile** keeps your edits for next time; **Reset this profile** restores its suggested targets. Recovery is limited to matching, eligible processes in the current account and session. Windows relaunches many helpers on demand; RAM Reclaim attempts to relaunch Explorer and the selected external apps using standard permissions when needed, and reports what it observed.

## Add personal knowledge

RAM Reclaim reads `knowledge.json` from the same directory as `close-apps.txt`. From **Knowledge**, choose **Open knowledge file** to open the JSON in a text editor. The app creates an empty file on first use. Add or edit entries, save the file and choose **Reload knowledge**. If the file is invalid, the app keeps the last successfully loaded advice and pauses prompt copying until the file is corrected and reloaded. Built-in advice takes priority, and personal entries add explanations without changing Keep choices or whether the app can stop an item.

**Unknown items** counts distinct process and service names that the app can include in a research prompt. Select the count to inspect the names by type. It updates on startup, after relevant inventory refreshes, and when you reload the knowledge file. Choose **Refresh unknown count** from **Knowledge** to scan both inventories again. When there are unknown items, choose **Copy research prompt** from the list or the **Knowledge** menu. It checks both inventories again and copies any remaining unknown names and the local knowledge file path to the clipboard. Review the prompt and paste it into a research assistant of your choice. An assistant with your permission to access that file can merge verified entries directly. Otherwise, ask it for the entries and merge them in your editor. Select **Reload knowledge** after the file is saved. Reading and reloading local knowledge and copying the prompt work offline. You choose when to share the prompt with a research assistant.

The file uses UTF-8 JSON. Add process entries to `processes` and service entries to `services`:

```json
{
  "schemaVersion": 1,
  "processes": [
    {
      "name": "example.exe",
      "purpose": "Explains the feature in plain language.",
      "impact": "Explains what ending the process could affect.",
      "source": "https://example.com/"
    }
  ],
  "services": []
}
```

Each entry needs `name`, `purpose` and `impact`. The optional `source` is a direct HTTP or HTTPS link. Names are case-insensitive, and the `.exe` suffix is optional for process names. Keep each name unique within its list. Service entries use the Windows service name. Leave uncertain items out until you can verify which program or feature they belong to.

Keep the file at or below 1 MiB, with no more than 1,000 entries per list. Names may contain up to 256 characters; purpose, impact and source may each contain up to 2,048 characters.
