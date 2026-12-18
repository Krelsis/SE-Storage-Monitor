# Copilot instructions

## Project

Space Engineers 2 Storage Monitor is a C# plugin that scans inventories on each active grid and reports storage, item quantities and fill percentages. See `README.md` for tags, settings and installation.

- `SE2` targets the retail game; `SE2-multiplayer-playtest` targets the multiplayer Playtest. Their game references, session discovery (`SE2StorageMonitor\SE2Core\Sessions.cs`) and packaging are branch-specific. Build each variant from its own branch, and carry applicable shared fixes to both without overwriting branch-specific code.
- `SE2StorageMonitor\Game\Hooks.cs` discovers block inventories, updates names and displays, and applies thresholds. `StorageMonitorLogic.cs` contains shared calculations and tag/name handling; `StorageMonitorSettings.cs` handles the scan interval.
- A block can have multiple tagged `InventoryComponent`s. Scan every component, not only a default-tagged inventory. The game's `InventoryComponent.Mass` tuple is `(Max, Current)`.
- Other plugins can add tags to block names. Update an existing parenthesized storage percentage in place wherever it appears; do not move it to the end or repeatedly append it. Preserve unrelated text.

## Validation

- Run focused checks with `dotnet run --project .\tests\StorageMonitorLogicChecks\StorageMonitorLogicChecks.csproj -c Release` when changing storage-name logic.
- Build and package each affected variant against its matching installed game assemblies. A successful build is not an in-game test; report any untested variant or multiplayer behavior.

## Releases and local launcher folders

When asked to prepare a release:

1. Select the appropriate new version and check `SE2StorageMonitor\dist` for existing output before building. Never overwrite an existing version's extracted folders or ZIPs; `package.ps1` deletes existing outputs for the selected version. Ask before replacing an existing release.
2. Run `.\SE2StorageMonitor\package.ps1 -Version <version>` separately on each corresponding branch. Confirm both builds succeed and verify the extracted packages and ZIPs. `dist` is generated and ignored by Git.
3. Give separate retail and Playtest release notes in copyable GitHub Markdown code blocks, describing the actual changes and any relevant testing limitations.
4. If asked to update local launchers, the user maintains `retail` and `multiplayer` folders under `E:\Tools\Coding\SourceTree Clones\C#\Space Engineers`. Copy the matching packaged plugin files into each `plugins\StorageMonitor` folder, preserving launcher `config.ini` and existing `storage-monitor.json` settings. Verify copied files against their package hashes.
5. A running game can lock plugin DLLs. Never terminate it or claim an update succeeded if copying fails; ask the user to save and close it, then retry and verify. Clearly report which launcher folders remain pending.

Do not commit, push, publish or create GitHub releases unless the user asks or approves. Report branch and release status accurately.
