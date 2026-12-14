using System.Globalization;
using System.Text.RegularExpressions;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Lcd;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.Game2.Simulation.WorldObjects.Items;
using Keen.VRage.Core.Game.Systems;
using SE2Core;

namespace SE2StorageMonitor.Game;

[FeatureDeclarations]
internal static class Hooks
{
    private const string IgnoreTag = "[StorageIgnore]";
    private const string MonitorTag = "[StorageMonitor]";
    private static readonly Regex ContainerStatusPattern = new(
        @"\s*\(\s*\d+(?:\.\d+)?%\s*\)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly HashSet<string> LoggedItemQueries = new(StringComparer.OrdinalIgnoreCase);
    private static object? _scannedSession;

    public static Feature Main = null!;

    public static void Declare()
    {
        Main = Feature.Define("Storage monitor", _ => { });
    }

    public static void Tick() => Main.Run(Scan);

    private static void Scan()
    {
        var session = Sessions.Server;
        if (!ReferenceEquals(session, _scannedSession))
        {
            _scannedSession = session;
            LoggedItemQueries.Clear();
            if (session is not null)
                Log.Write("Reset storage monitor state for the newly selected server session.");
        }

        if (session is null)
            return;

        var grids = new List<GridState>();
        foreach (var gridEntity in session.GetEntitiesOfType<CubeGridComponent>())
        {
            var grid = gridEntity.TryGet<CubeGridComponent>();
            if (grid is null || grid.GridClosing)
                continue;

            var state = new GridState(grid);
            grid.VisitAllBlocksWithComponent<CubeBlockComponent>(
                block => CollectBlock(state, block),
                includeSubgrids: false);
            grids.Add(state);
        }

        foreach (var grid in grids)
        {
            grid.Aggregate();
            UpdateContainerNames(grid);
            UpdateDisplays(grid);
            UpdateThresholdDevices(grid);
        }
    }

    private static void CollectBlock(GridState state, CubeBlockComponent block)
    {
        var entity = block.Entity;
        var functional = entity.TryGet<FunctionalBlockComponent>();
        var name = functional?.DisplayName.RawText ?? functional?.DisplayName.ToString() ?? string.Empty;
        var normalizedName = StorageMonitorLogic.NormalizeTagCasing(name);
        if (functional is not null && !string.Equals(name, normalizedName, StringComparison.Ordinal))
        {
            functional.DisplayName = new Keen.VRage.Library.Localization.LocalizableText(normalizedName);
            name = normalizedName;
        }
        if (StorageMonitorLogic.HasTag(name, IgnoreTag))
            return;

        foreach (var component in entity.Components)
        {
            if (component is not InventoryComponent inventory)
                continue;

            var (maximumMass, currentMass) = inventory.Mass;
            state.Inventories.Add(new InventoryDevice(
                inventory,
                functional,
                name,
                StorageMonitorLogic.ResponsibilityOf(name),
                (double)currentMass,
                (double)maximumMass));
        }

        var lcd = entity.TryGet<LcdMultiPanelComponent>();
        if (lcd is not null)
            state.Displays.Add(new DisplayDevice(lcd, functional, name));

        if (functional is not null)
        {
            var responsibility = StorageMonitorLogic.ResponsibilityOf(name);
            if (StorageMonitorLogic.HasTag(name, MonitorTag))
            {
                var powerable = entity.TryGet<PowerableBlockComponent>();
                if (powerable is not null)
                    state.ThresholdDevices.Add(new ThresholdDevice(powerable, name, responsibility));
            }
        }
    }

    private static void UpdateContainerNames(GridState grid)
    {
        foreach (var group in grid.Inventories
                     .Where(inventory => inventory.Functional is not null)
                     .GroupBy(inventory => inventory.Functional!))
        {
            var functional = group.Key;
            var rawName = functional.DisplayName.RawText ?? string.Empty;
            var baseName = ContainerStatusPattern.Replace(rawName, string.Empty).TrimEnd();
            var percentage = StorageMonitorLogic.Percentage(
                group.Sum(inventory => inventory.Mass),
                group.Sum(inventory => inventory.Capacity));
            var updatedName = $"{baseName} ({Math.Round(percentage).ToString("0", CultureInfo.InvariantCulture)}%)";
            if (!string.Equals(rawName, updatedName, StringComparison.Ordinal))
                functional.DisplayName = new Keen.VRage.Library.Localization.LocalizableText(updatedName);
        }
    }

    private static void UpdateDisplays(GridState grid)
    {
        foreach (var display in grid.Displays)
        {
            if (StorageMonitorLogic.HasTag(display.BlockName, IgnoreTag))
                continue;

            for (var surfaceIndex = 0; surfaceIndex < display.Lcd.SurfaceCount; surfaceIndex++)
            {
                var surfaceName = display.Lcd.GetSurfaceEffectiveDisplayName(surfaceIndex);
                var normalizedSurfaceName = StorageMonitorLogic.NormalizeTagCasing(surfaceName);
                if (!string.Equals(surfaceName, normalizedSurfaceName, StringComparison.Ordinal))
                {
                    display.Lcd.SetSurfaceDisplayName(surfaceIndex, normalizedSurfaceName);
                    surfaceName = normalizedSurfaceName;
                }
                if (StorageMonitorLogic.HasTag(surfaceName, IgnoreTag))
                    continue;

                var responsibility = StorageMonitorLogic.HasTag(surfaceName, "[StorageResponsibility]")
                    ? StorageMonitorLogic.ResponsibilityOf(surfaceName)
                    : display.Responsibility;
                if (StorageMonitorLogic.TryGetStorageItemPattern(surfaceName, out var itemPattern))
                {
                    var queryKey = $"{grid.Name}|{responsibility}|{itemPattern}";
                    var quantity = grid.SumItemQuantity(
                        itemPattern,
                        responsibility,
                        false,
                        out var inventoryCount,
                        out var scannedStackCount,
                        out var matchingStackCount,
                        out _);
                    var queryState = $"{queryKey}|{grid.Inventories.Count > 0}|{inventoryCount > 0}|"
                        + $"{scannedStackCount > 0}|{matchingStackCount > 0}";
                    if (LoggedItemQueries.Add(queryState))
                    {
                        grid.SumItemQuantity(
                            itemPattern,
                            responsibility,
                            true,
                            out _,
                            out _,
                            out _,
                            out var sampleNames);
                        var responsibilitySummary = string.Join(
                            ",",
                            grid.Inventories
                                .GroupBy(inventory => inventory.Responsibility, StringComparer.OrdinalIgnoreCase)
                                .Select(group => $"{group.Key}:{group.Count()}"));
                        Log.Write(
                            $"Storage item query '{itemPattern}' on grid '{grid.Name}' "
                            + $"(responsibility={responsibility}; captured={grid.Inventories.Count}; "
                            + $"groups={responsibilitySummary}): inventories={inventoryCount}, "
                            + $"stacks={scannedStackCount}, matches={matchingStackCount}, "
                            + $"quantity={quantity:0.##}; samples={string.Join(" | ", sampleNames)}.");
                    }

                    var title = StorageMonitorLogic.FormatTitle(itemPattern);
                    var text = $"{title}\n---\n{StorageMonitorLogic.FormatQuantity(quantity)}";
                    var current = display.Lcd.GetSurfaceState(surfaceIndex).Text;
                    if (!string.Equals(current, text, StringComparison.Ordinal))
                        display.Lcd.SetSurfaceText(surfaceIndex, text);
                    continue;
                }

                if (surfaceName.IndexOf("[StorageStatus]", StringComparison.OrdinalIgnoreCase) < 0
                    && surfaceName.IndexOf("[StorageSummary]", StringComparison.OrdinalIgnoreCase) < 0
                    && surfaceName.IndexOf("[StorageMass]", StringComparison.OrdinalIgnoreCase) < 0
                    && surfaceName.IndexOf("[StorageVolume]", StringComparison.OrdinalIgnoreCase) < 0
                    && surfaceName.IndexOf("[StorageMaxVolume]", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                var metrics = grid.GetMetrics(responsibility);
                var textSummary = $"Storage Summary\n"
                    + $"Mass: {FormatMass(metrics.Mass)}\n"
                    + $"Stored: {FormatMass(metrics.Mass)}\n"
                    + $"Capacity: {FormatMass(metrics.Capacity)}\n"
                    + $"Used: {StorageMonitorLogic.Percentage(metrics.Mass, metrics.Capacity):0.##}%";
                var currentSummary = display.Lcd.GetSurfaceState(surfaceIndex).Text;
                if (!string.Equals(currentSummary, textSummary, StringComparison.Ordinal))
                    display.Lcd.SetSurfaceText(surfaceIndex, textSummary);
            }
        }
    }

    private static void UpdateThresholdDevices(GridState grid)
    {
        foreach (var device in grid.ThresholdDevices)
        {
            var metrics = grid.GetMetrics(device.Responsibility);
            var percentage = StorageMonitorLogic.Percentage(metrics.Mass, metrics.Capacity);
            bool? enabled = null;

            if (HasThreshold(device.Name, "[OffWhenTotalStorageFull]", out var threshold))
                enabled = percentage >= (threshold ?? 98) ? false : true;
            else if (HasThreshold(device.Name, "[OnWhenTotalStorageFull]", out threshold))
                enabled = percentage >= (threshold ?? 98) ? true : false;
            else if (HasThreshold(device.Name, "[OffWhenTotalStorageMoreThanEqualTo]", out threshold))
                enabled = percentage >= (threshold ?? 0) ? false : true;
            else if (HasThreshold(device.Name, "[OffWhenTotalStorageMoreThan]", out threshold))
                enabled = percentage > (threshold ?? 0) ? false : true;
            else if (HasThreshold(device.Name, "[OnWhenTotalStorageMoreThanEqualTo]", out threshold))
                enabled = percentage >= (threshold ?? 0) ? true : false;
            else if (HasThreshold(device.Name, "[OnWhenTotalStorageMoreThan]", out threshold))
                enabled = percentage > (threshold ?? 0) ? true : false;

            if (enabled is not null && device.Block.Enabled != enabled)
                device.Block.Enabled = enabled.Value;
        }
    }

    private static bool HasThreshold(string name, string tag, out double? threshold)
    {
        threshold = null;
        var index = name.IndexOf(tag, StringComparison.OrdinalIgnoreCase);
        if (index < 0)
            return false;

        var suffix = name[(index + tag.Length)..];
        var match = Regex.Match(suffix, @"^\s*:\s*([-+]?\d+(?:\.\d+)?)");
        if (match.Success
            && double.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            threshold = value;
        }

        return true;
    }

    private static string FormatMass(double kilograms)
    {
        if (kilograms >= 1_000_000)
            return $"{kilograms / 1_000_000:0.###} kt";
        if (kilograms >= 1_000)
            return $"{kilograms / 1_000:0.###} t";
        return $"{kilograms:0.###} kg";
    }

    private sealed class GridState
    {
        public GridState(CubeGridComponent grid)
        {
            Grid = grid;
            Name = grid.DisplayName.ToString();
        }

        public CubeGridComponent Grid { get; }
        public string Name { get; }
        public List<InventoryDevice> Inventories { get; } = new();
        public List<DisplayDevice> Displays { get; } = new();
        public List<ThresholdDevice> ThresholdDevices { get; } = new();
        private Dictionary<string, StorageMetrics> MetricsByResponsibility { get; set; } =
            new(StringComparer.OrdinalIgnoreCase);

        public void Aggregate()
        {
            MetricsByResponsibility = Inventories
                .GroupBy(inventory => inventory.Responsibility, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    group => group.Key,
                    group => StorageMonitorLogic.Aggregate(
                        group.Select(inventory => (inventory.Mass, inventory.Capacity))),
                    StringComparer.OrdinalIgnoreCase);
        }

        public StorageMetrics GetMetrics(string responsibility) =>
            MetricsByResponsibility.TryGetValue(responsibility, out var metrics)
                ? metrics
                : default;

        public double SumItemQuantity(
            string pattern,
            string responsibility,
            bool captureSamples,
            out int inventoryCount,
            out int scannedStackCount,
            out int matchingStackCount,
            out List<string> sampleNames)
        {
            var quantity = 0d;
            inventoryCount = 0;
            scannedStackCount = 0;
            matchingStackCount = 0;
            sampleNames = new List<string>();
            foreach (var inventory in Inventories
                         .Where(item => string.Equals(item.Responsibility, responsibility, StringComparison.OrdinalIgnoreCase)))
            {
                inventoryCount++;
                foreach (var stack in inventory.Inventory.Items)
                {
                    scannedStackCount++;
                    var definition = stack.Definition;
                    var displayName = definition.DisplayName.ToString();
                    var localizationKey = definition.DisplayName.TextId.ToString();
                    var debugName = definition.DebugName;
                    var shortDebugName = definition.DebugNameShort;
                    if (captureSamples && sampleNames.Count < 5)
                        sampleNames.Add($"{displayName}/{localizationKey}/{shortDebugName}={stack.Amount}");

                    if (StorageMonitorLogic.MatchesAnyItemPattern(
                        pattern,
                        displayName,
                        localizationKey,
                        debugName,
                        shortDebugName))
                    {
                        quantity += (double)stack.Amount;
                        matchingStackCount++;
                    }
                }
            }

            return quantity;
        }
    }

    private sealed class InventoryDevice
    {
        public InventoryDevice(
            InventoryComponent inventory,
            FunctionalBlockComponent? functional,
            string name,
            string responsibility,
            double mass,
            double capacity)
        {
            Inventory = inventory;
            Functional = functional;
            Name = name;
            Responsibility = responsibility;
            Mass = mass;
            Capacity = capacity;
        }

        public InventoryComponent Inventory { get; }
        public FunctionalBlockComponent? Functional { get; }
        public string Name { get; }
        public string Responsibility { get; }
        public double Mass { get; }
        public double Capacity { get; }
    }

    private sealed record DisplayDevice(
        LcdMultiPanelComponent Lcd,
        FunctionalBlockComponent? Functional,
        string BlockName)
    {
        public string Responsibility => StorageMonitorLogic.ResponsibilityOf(BlockName);
    }

    private sealed record ThresholdDevice(
        PowerableBlockComponent Block,
        string Name,
        string Responsibility);
}
