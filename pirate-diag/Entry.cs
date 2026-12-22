using System.Diagnostics;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using DistantWorlds.Types;
using HarmonyLib;

namespace PirateDiag;

/// <summary>
/// Diagnostic only: writes the game's own code of the pirate methods (readable only while the game runs) to
/// data\Logs\PirateDiag.il.txt, and logs every pirate faction made or torn down, with the call stack and what it has,
/// to data\Logs\PirateDiag.log. Changes nothing in the game.
/// </summary>
public static class Entry
{
    private static readonly object Gate = new();
    private static string logPath, ilPath;
    private static bool started;
    private static int made, torn, topups;
    private static Galaxy galaxy;
    private static readonly Dictionary<string, int> Stacks = new();

    public static void Init()
    {
        if (started) return;
        started = true;
        string logs = Path.Combine(AppContext.BaseDirectory, "data", "Logs");
        logPath = Path.Combine(logs, "PirateDiag.log");
        ilPath = Path.Combine(logs, "PirateDiag.il.txt");
        File.WriteAllText(logPath, "");
        File.WriteAllText(ilPath, "");
        Log($"Init, process {Environment.ProcessId}");
        try
        {
            var h = new Harmony("piratediag");
            foreach (var m in Declared(typeof(Galaxy)).Where(m => m.Name is "GenerateLonePirateEmpire" or "GeneratePirateEmpire")
                         .GroupBy(m => m.Name).Select(g => g.OrderByDescending(m => m.GetParameters().Length).First()))
                Patch(h, m, null, nameof(Made));
            Patch(h, AccessTools.Method(typeof(Galaxy), "TopupLonePirates"), nameof(BeforeTopup), nameof(AfterTopup));
            Patch(h, AccessTools.Method(typeof(Empire), "CompleteTeardown", new[] { typeof(Empire), typeof(bool) }), nameof(Torn), null);
        }
        catch (Exception ex) { Log("patch failed: " + ex); }
        new Thread(DumpCode) { IsBackground = true, Name = "PirateDiag IL" }.Start();
        new Thread(Summary) { IsBackground = true, Name = "PirateDiag summary" }.Start();
        Chain();
    }

    private static IEnumerable<MethodInfo> Declared(Type t) =>
        t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly);

    private static void Patch(Harmony h, MethodBase m, string prefix, string postfix)
    {
        if (m == null) { Log("missing method"); return; }
        try
        {
            h.Patch(m, prefix == null ? null : new HarmonyMethod(typeof(Entry), prefix), postfix == null ? null : new HarmonyMethod(typeof(Entry), postfix));
            Log("watching " + Sig(m));
        }
        catch (Exception ex) { Log($"not watched {Sig(m)}: {ex.Message}"); }
    }

    private static string Sig(MethodBase m) => $"{m.DeclaringType?.Name}.{m.Name}({string.Join(", ", m.GetParameters().Select(p => p.ParameterType.Name))})";

    private static string Describe(Empire e) => e == null ? "null" :
        $"#{e.EmpireId} [{e.Name}] active={e.Active} pirate={e.IsPirate} lone={e.IsLonePirate} type={e.PirateFactionType} mode={e.SpecialMode} race={e.DominantRaceId} ships={e.Ships?.Count} colonies={e.Colonies?.Count} templates={e.FleetTemplates?.Count}";

    private static string Stack() => string.Join("\n", new StackTrace(2, false).GetFrames().Select(f => f.GetMethod()).Where(x => x != null)
        .Take(14).Select(x => $"      at {x.DeclaringType?.Name}.{x.Name}"));

    /// <summary>Each different stack in full once; repeats only counted, and the first 40 events in one line.</summary>
    private static void Event(string what, int n, Empire e)
    {
        string stack = Stack();
        int seen;
        lock (Stacks) { Stacks.TryGetValue(what + stack, out seen); Stacks[what + stack] = seen + 1; }
        if (seen == 0) Log($"{what} {n}: {Describe(e)}\n{stack}");
        else if (n <= 40 || n % 100 == 0) Log($"{what} {n}: {Describe(e)}");
    }

    public static void Made(Galaxy __instance, Empire __result)
    {
        try { galaxy = __instance; Event("made", Interlocked.Increment(ref made), __result); } catch (Exception ex) { Log("made: " + ex.Message); }
    }

    public static void Torn(Empire __instance)
    {
        try { Event("torn down", Interlocked.Increment(ref torn), __instance); } catch (Exception ex) { Log("torn: " + ex.Message); }
    }

    public static void BeforeTopup(Galaxy __instance, out int __state)
    {
        __state = made;
        galaxy = __instance;
        try
        {
            if (Interlocked.Increment(ref topups) > 5) return;
            var pirates = __instance.Empires.ToArray().Where(e => e != null && e.IsPirate).ToList();
            Log($"topup {topups}: {pirates.Count} pirates, {pirates.Count(e => e.IsLonePirate)} lone, {pirates.Count(e => e.IsLonePirate && e.Active)} lone and active");
            foreach (var e in pirates) Log("   " + Describe(e));
        }
        catch (Exception ex) { Log("topup: " + ex.Message); }
    }

    public static void AfterTopup(int __state)
    {
        if (topups <= 20) Log($"topup {topups} made {made - __state}");
    }

    private static void Summary()
    {
        string last = null;
        while (true)
        {
            Thread.Sleep(10000);
            try
            {
                string now = $"total: made {made}, torn down {torn}, topups {topups}; galaxy: {galaxy?.Empires?.Count} factions, {galaxy?.FleetTemplates?.Count} fleet templates, {galaxy?.ArmyTemplates?.Count} army templates";
                if (now != last) Log(now);
                last = now;
            }
            catch (Exception ex) { Log("summary: " + ex.Message); }
        }
    }

    private static readonly string[] Wanted =
    {
        "Galaxy.TopupLonePirates", "Galaxy.GenerateLonePirateEmpire", "Galaxy.GeneratePirateEmpire", "Empire.CheckEliminateEmpire",
        "Empire.CompleteTeardown", "Empire.DoTasksLonePirateEmpire", "Empire.PerformLonePiratePlayerShipLoss", "Ship.CompleteTeardown",
        "FleetTemplateList.ReadFromStream", "FleetTemplateList.WriteToStream", "FleetTemplate.ReadFromStream",
        "FleetTemplateItemList.ReadFromStream", "FleetTemplateList.CloneWithNewIds", "ArmyTemplateList.CloneWithNewIds",
    };

    private static readonly HashSet<string> Targets = new()
    {
        "TopupLonePirates", "GenerateLonePirateEmpire", "GeneratePirateEmpire", "CheckEliminateEmpire", "CloneWithNewIds",
    };

    private static void DumpCode()
    {
        var clock = Stopwatch.StartNew();
        int read = 0, failed = 0;
        foreach (string w in Wanted)
        {
            string[] p = w.Split('.');
            var t = typeof(Galaxy).Assembly.GetType("DistantWorlds.Types." + p[0]);
            foreach (var m in t == null ? Enumerable.Empty<MethodInfo>() : Declared(t).Where(m => m.Name == p[1])) Dump(m);
        }
        var callers = new List<MethodBase>();
        foreach (var asm in new[] { typeof(Galaxy).Assembly, typeof(DistantWorlds2.DWGame).Assembly }.Distinct())
        {
            Type[] types;
            try { types = asm.GetTypes(); } catch (ReflectionTypeLoadException ex) { types = ex.Types.Where(x => x != null).ToArray(); }
            foreach (var t in types.Where(t => !t.ContainsGenericParameters))
            {
                foreach (var m in Declared(t))
                {
                    if (m.IsAbstract || m.ContainsGenericParameters) continue;
                    try
                    {
                        read++;
                        foreach (var (op, arg) in PatchProcessor.ReadMethodBody(m))
                            if (arg is MethodBase c && Targets.Contains(c.Name))
                            {
                                Il($"CALL {Sig(m)} -> {Sig(c)}");
                                if (!callers.Contains(m)) callers.Add(m);
                            }
                    }
                    catch { failed++; }
                }
            }
        }
        foreach (var m in callers.Where(m => !Wanted.Contains(m.DeclaringType?.Name + "." + m.Name))) Dump(m);
        Il("END");
        Log($"code read in {clock.ElapsedMilliseconds} ms: {read} methods, {failed} unreadable, {callers.Count} callers");
    }

    private static void Dump(MethodBase m)
    {
        try
        {
            var sb = new StringBuilder($"=== {Sig(m)}\n");
            int i = 0;
            foreach (var ci in PatchProcessor.GetOriginalInstructions(m)) sb.Append($"{i++,5} ").Append(ci).Append('\n');
            Il(sb.ToString().TrimEnd());
        }
        catch (Exception ex) { Il($"=== {Sig(m)} unreadable: {ex.Message}"); }
    }

    private static void Chain()
    {
        string chain = Path.Combine(Path.GetDirectoryName(typeof(Entry).Assembly.Location), "chain.txt");
        if (!File.Exists(chain)) { Log("no chain.txt: only this diagnostic is injected"); return; }
        try
        {
            var asm = Assembly.LoadFrom(File.ReadAllText(chain).Trim());
            asm.GetType("DW2ModLauncher.Loader.Entry").GetMethod("Init", BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
            Log("launcher loader started");
        }
        catch (Exception ex) { Log("chain failed: " + ex); }
    }

    private static void Il(string text) { lock (Gate) File.AppendAllText(ilPath, text + "\n"); }

    private static void Log(string text) { lock (Gate) File.AppendAllText(logPath, $"{DateTime.Now:HH:mm:ss.fff} {text}\n"); }
}
