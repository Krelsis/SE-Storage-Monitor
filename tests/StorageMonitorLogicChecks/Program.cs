using SE2StorageMonitor;

static void Check(string name, double value, string expected)
{
    var actual = StorageMonitorLogic.UpdateContainerStatus(name, value);
    if (actual != expected)
        throw new Exception($"Expected '{expected}', got '{actual}'");
}

Check("Connector [AutoRecharge]", 12, "Connector [AutoRecharge] (12%)");
Check("Connector (0%) [AutoRecharge]", 12, "Connector (12%) [AutoRecharge]");
Check("Connector [AutoRecharge] (99.25%) [Other]", 18, "Connector [AutoRecharge] (18%) [Other]");
Check("Connector ( 20% ) [AutoRecharge]", 20, "Connector (20%) [AutoRecharge]");
Check("Connector (12%) [AutoRecharge]", 12, "Connector (12%) [AutoRecharge]");
Check("Connector (12%) [AutoRecharge] (90%)", 13, "Connector (13%) [AutoRecharge]");
Check("Connector (12%) [AutoRecharge] (90%) [Other] (22%)", 13, "Connector (13%) [AutoRecharge] [Other]");
Check("Connector (12%)(90%)Tail", 13, "Connector (13%)Tail");
Check("Connector (12%) (90%)Tail", 13, "Connector (13%) Tail");

var name = "Connector [AutoRecharge]";
for (var i = 0; i < 10; i++)
    name = StorageMonitorLogic.UpdateContainerStatus(name, i);
Check(name, 10, "Connector [AutoRecharge] (10%)");
Console.WriteLine("Storage name checks passed.");
