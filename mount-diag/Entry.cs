using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using DistantWorlds.Types;
using HarmonyLib;
using Stride.Core.IO;

namespace MountDiag;

/// <summary>
/// Logs every call that mounts a Workshop mod's folder (DwModSupport.GetVfsSteamMod / CreateVfsSteamModAsync, Stride's
/// VirtualFileSystem.RegisterProvider) with time, thread and managed call stack, plus the first calls of the methods that
/// can reach them. With chain.txt beside this DLL (one line: the path of DW2ModLauncher.Loader.dll), it then starts the
/// launcher's loader the way the game would, so the same log covers a launcher start.
/// </summary>
public static class Entry
{
    private static readonly object Gate = new();
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static readonly ConcurrentDictionary<string, int> Seen = new();
    private static string logPath;
    private static bool started;

    public static void Init()
    {
        if (started) return;
        started = true;
        string root = AppContext.BaseDirectory;
        logPath = Path.Combine(root, "data", "Logs", "MountDiag.log");
        Directory.CreateDirectory(Path.GetDirectoryName(logPath));
        File.WriteAllText(logPath, "");
        Log($"Init on thread {Thread.CurrentThread.ManagedThreadId}, process {Environment.ProcessId}, args: {Environment.CommandLine}");
        try
        {
            var harmony = new Harmony("mountdiag");
            var t = typeof(DwModSupport);
            var watched = new List<MethodBase>
            {
                AccessTools.Method(t, "GetVfsSteamMod"),
                AccessTools.Method(t, "CreateVfsSteamModAsync"),
                AccessTools.Method(typeof(VirtualFileSystem), nameof(VirtualFileSystem.RegisterProvider)),
                AccessTools.Method(t, nameof(DwModSupport.ListModBundles)),
                AccessTools.Method(t, nameof(DwModSupport.EnumerateAllMods)),
                AccessTools.Method(t, nameof(DwModSupport.GetModLocation)),
                AccessTools.Method(t, nameof(DwModSupport.GetModAbsolutePath)),
            };
            watched.AddRange(t.GetMethods(BindingFlags.Public | BindingFlags.Static).Where(m => m.Name == nameof(DwModSupport.ListDataFiles)));
            foreach (var m in watched)
            {
                if (m == null) { Log("missing method"); continue; }
                DumpIl(m);
                string sig = $"{m.DeclaringType.Name}.{m.Name}({string.Join(", ", m.GetParameters().Select(p => p.ParameterType.Name))})";
                try
                {
                    harmony.Patch(m, prefix: new HarmonyMethod(typeof(Entry), nameof(Prefix)));
                    Log("watching " + sig);
                }
                catch (Exception ex)
                {
                    Log($"not watched {sig}: {ex.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            Log("patch failed: " + ex);
        }
        Chain(root);
    }

    private static void Chain(string root)
    {
        string chain = Path.Combine(Path.GetDirectoryName(typeof(Entry).Assembly.Location), "chain.txt");
        if (!File.Exists(chain))
        {
            Log("no chain.txt: only this diagnostic is injected");
            return;
        }
        string loader = File.ReadAllText(chain).Trim();
        try
        {
            Log("chaining to " + loader);
            var asm = Assembly.LoadFrom(loader);
            asm.GetType("DW2ModLauncher.Loader.Entry").GetMethod("Init", BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
            Log("launcher loader Init returned");
        }
        catch (Exception ex)
        {
            Log("chain failed: " + ex);
        }
    }

    private static void DumpIl(MethodBase m)
    {
        if (m.DeclaringType != typeof(DwModSupport) || !m.Name.Contains("VfsSteamMod")) return;
        try
        {
            var sb = new StringBuilder($"IL of {m.Name}:\n");
            foreach (var ci in PatchProcessor.GetOriginalInstructions(m))
                sb.Append("    ").Append(ci).Append('\n');
            Log(sb.ToString().TrimEnd());
        }
        catch (Exception ex)
        {
            Log($"IL of {m.Name} unreadable: {ex.Message}");
        }
    }

    public static void Prefix(MethodBase __originalMethod, object[] __args)
    {
        try
        {
            string name = __originalMethod.Name;
            int thread = Thread.CurrentThread.ManagedThreadId;
            string arg = __args.Length == 0 ? "" : __args[0] is VirtualFileProviderBase p ? p.RootPath : Convert.ToString(__args[0]);
            bool mount = name.Contains("VfsSteamMod") || name == nameof(VirtualFileSystem.RegisterProvider);
            // Mounts always with their stack; the rest only the first 3 times per thread, as they run often.
            int n = Seen.AddOrUpdate(name + "#" + thread, 1, (_, v) => v + 1);
            if (!mount && n > 3) return;
            string stack = string.Join("\n", new StackTrace(2, false).GetFrames().Take(mount ? 40 : 14)
                .Select(f => f.GetMethod()).Where(x => x != null)
                .Select(x => $"      at {x.DeclaringType?.FullName}.{x.Name}"));
            Log($"{name}({arg}) thread {thread}{(Thread.CurrentThread.IsThreadPoolThread ? " pool" : "")} call {n}\n{stack}");
        }
        catch
        {
        }
    }

    private static void Log(string text)
    {
        lock (Gate)
        {
            File.AppendAllText(logPath, $"{DateTime.Now:HH:mm:ss.fff} +{Clock.ElapsedMilliseconds,6}ms {text}\n");
        }
    }
}
