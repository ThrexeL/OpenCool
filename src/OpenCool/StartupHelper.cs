using System.Diagnostics;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace OpenCool;

/// <summary>
/// "Start with Windows" is an elevated logon scheduled task rather than a Run
/// registry value: a Run entry for an administrator app shows a UAC prompt at
/// every logon, while a task with RunLevel Highest starts silently. Legacy Run
/// entries from older versions are migrated and removed.
/// </summary>
internal static class StartupHelper
{
    internal const string TaskName = "OpenCool";
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "OpenCool";

    public static bool IsEnabled()
    {
        if (Run("schtasks.exe", "/Query", "/TN", TaskName).ExitCode == 0)
            return true;
        return LegacyRunEntryExists();
    }

    /// <summary>
    /// Moves a Run entry from an older version to the logon task, preserving the
    /// user's "start with Windows" setting. Call while elevated (at startup).
    /// </summary>
    public static void MigrateLegacyEntry()
    {
        if (!LegacyRunEntryExists())
            return;
        if (Run("schtasks.exe", "/Query", "/TN", TaskName).ExitCode == 0)
            DeleteLegacyRunEntry();
        else
            Set(true);
    }

    private static bool LegacyRunEntryExists()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
            return key?.GetValue(RunValueName) is not null;
        }
        catch
        {
            return false;
        }
    }

    public static void Set(bool enabled)
    {
        if (!enabled)
        {
            // Deleting a task that does not exist is not an error worth showing.
            Run("schtasks.exe", "/Delete", "/TN", TaskName, "/F");
            DeleteLegacyRunEntry();
            return;
        }

        string file = Path.Combine(Path.GetTempPath(), $"opencool-task-{Guid.NewGuid():N}.xml");
        try
        {
            File.WriteAllText(file, BuildTaskXml(), Encoding.Unicode);
            var (exitCode, output) = Run("schtasks.exe",
                "/Create", "/TN", TaskName, "/XML", file, "/F");
            if (exitCode != 0)
                throw new InvalidOperationException(
                    $"Could not create the startup task: {output.Trim()}");
            DeleteLegacyRunEntry();
        }
        finally
        {
            try { File.Delete(file); }
            catch { /* best effort */ }
        }
    }

    /// <summary>Removes the Run entry that older OpenCool versions created.</summary>
    private static void DeleteLegacyRunEntry()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            key?.DeleteValue(RunValueName, throwOnMissingValue: false);
        }
        catch { /* best effort */ }
    }

    private static string BuildTaskXml()
    {
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        string sid = identity.User?.Value
            ?? throw new InvalidOperationException("Cannot determine the current user.");
        string executable = System.Security.SecurityElement.Escape(Application.ExecutablePath)!;
        return $"""
<Task version="1.3" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
  <RegistrationInfo>
    <Description>Starts OpenCool at logon with the rights its hardware sensors need.</Description>
  </RegistrationInfo>
  <Triggers>
    <LogonTrigger>
      <Enabled>true</Enabled>
      <UserId>{sid}</UserId>
    </LogonTrigger>
  </Triggers>
  <Principals>
    <Principal id="Author">
      <UserId>{sid}</UserId>
      <LogonType>InteractiveToken</LogonType>
      <RunLevel>HighestAvailable</RunLevel>
    </Principal>
  </Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <AllowHardTerminate>true</AllowHardTerminate>
    <StartWhenAvailable>false</StartWhenAvailable>
    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
    <IdleSettings>
      <StopOnIdleEnd>false</StopOnIdleEnd>
      <RestartOnIdle>false</RestartOnIdle>
    </IdleSettings>
    <AllowStartOnDemand>true</AllowStartOnDemand>
    <Enabled>true</Enabled>
    <Hidden>false</Hidden>
    <RunOnlyIfIdle>false</RunOnlyIfIdle>
    <WakeToRun>false</WakeToRun>
    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
    <Priority>7</Priority>
  </Settings>
  <Actions Context="Author">
    <Exec>
      <Command>{executable}</Command>
    </Exec>
  </Actions>
</Task>
""";
    }

    private static (int ExitCode, string Output) Run(string file, params string[] arguments)
    {
        var start = new ProcessStartInfo(file)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (string argument in arguments)
            start.ArgumentList.Add(argument);
        using Process process = Process.Start(start)
            ?? throw new InvalidOperationException($"Could not start {file}.");
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(15000))
        {
            try { process.Kill(entireProcessTree: true); } catch { /* already exited */ }
            return (-1, $"{file} timed out.");
        }
        return (process.ExitCode, output.GetAwaiter().GetResult() + error.GetAwaiter().GetResult());
    }
}
