# SE2 Storage Monitor

An SE2 plugin that monitors storage inventories on each active grid and publishes summaries and item quantities to LCD surfaces.

## Installation

Build the `SE2StorageMonitor` project in Release mode:

```powershell
dotnet build SE2StorageMonitor.sln -c Release
```

Launch Space Engineers 2 with the plugin DLL:

```text
-plugins:<path-to-SE2StorageMonitor.dll>
```

The plugin scans the authoritative game session and resets its scan state when the active world changes.

## Display tags

Add a tag to an LCD block or LCD surface name.
Recognized tags are matched case-insensitively and corrected to canonical casing, including Title Case for item names.

| Tag | Result |
|---|---|
| `[StorageStatus]` | Storage summary |
| `[StorageSummary]` | Storage summary |
| `[StorageMass]` | Current stored mass |
| `[StorageVolume]` | Stored volume when available |
| `[StorageMaxVolume]` | Maximum storage capacity |
| `[Storage:<item>]` | Item name and quantity across all inventories on the responsibility grid |

### Item quantity examples

- `[Storage:Ice]` shows Ice and the summed quantity of matching item stacks.
- `[Storage:Ore]` matches all ore item names containing `Ore`.
- `[Storage:IronOre]` matches Iron Ore only.
- `[Storage:*Ore]` matches item names ending in Ore.
- `[Storage:%Ore]` has the same wildcard meaning as `*Ore`.
- Matching is case-insensitive.

`*` and `%` are wildcard characters. Escape either one with a backslash to match it literally, for example `[Storage:\\*Ore]`. A backslash before any other character is preserved as a normal backslash.

## Selective responsibility groups

Use `[StorageResponsibility]:[Name]` on the plugin/scan-owning block and inventories/displays that belong to the same group. Blocks without a responsibility tag use `Default`.

## Threshold devices

Powerable blocks can use these tags:

- `[OffWhenTotalStorageFull]`
- `[OffWhenTotalStorageMoreThan]:###`
- `[OffWhenTotalStorageMoreThanEqualTo]:###`
- `[OnWhenTotalStorageFull]`
- `[OnWhenTotalStorageMoreThan]:###`
- `[OnWhenTotalStorageMoreThanEqualTo]:###`

Add `[StorageIgnore]` to skip a block.
