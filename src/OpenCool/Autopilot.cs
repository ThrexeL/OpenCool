using System.Diagnostics;
using System.Windows.Forms;

namespace OpenCool;

/// <summary>
/// Watches configured executables and requests cooling after the configured
/// delays. Replaces Camomile's ProgramAutopilot.db rules with local JSON.
/// </summary>
internal sealed class AutopilotEngine : IDisposable
{
    private readonly AppSettings settings;
    private readonly Action<bool> requestCooling;
    private readonly System.Windows.Forms.Timer timer;
    private bool observed;
    private bool? applied;
    private DateTime? since;

    public AutopilotEngine(AppSettings settings, Action<bool> requestCooling)
    {
        this.settings = settings;
        this.requestCooling = requestCooling;
        timer = new System.Windows.Forms.Timer { Interval = 1500 };
        timer.Tick += (_, _) => Tick();
    }

    public void Start() => timer.Start();

    private static string Normalize(string name) =>
        name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;

    private void Tick()
    {
        var rules = settings.Programs.Where(r => r.Enabled).ToList();
        if (!settings.AutopilotEnabled || rules.Count == 0)
        {
            applied = null;
            observed = false;
            since = null;
            return;
        }

        bool anyRunning = false;
        try
        {
            foreach (Process process in Process.GetProcesses())
            {
                using (process)
                {
                    string name = process.ProcessName;
                    if (rules.Any(r => string.Equals(Normalize(r.Name), Normalize(name),
                            StringComparison.OrdinalIgnoreCase)))
                    {
                        anyRunning = true;
                        break;
                    }
                }
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // Process may have exited during enumeration.
        }

        if (applied == anyRunning)
            return;

        if (anyRunning != observed)
        {
            observed = anyRunning;
            since = DateTime.Now;
        }
        since ??= DateTime.Now;

        int delay = anyRunning ? rules.Max(r => r.CoolOnDelaySeconds)
                               : rules.Max(r => r.CoolOffDelaySeconds);
        if ((DateTime.Now - since.Value).TotalSeconds < delay)
            return;

        applied = anyRunning;
        since = null;
        requestCooling(anyRunning);
    }

    public void Dispose()
    {
        timer.Stop();
        timer.Dispose();
    }
}
