using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Win32;

namespace PhonePad.App;

/// <summary>Firewall rule, autostart and elevation.</summary>
internal static class SystemSetup
{
    public const string AddFirewallArgument = "--add-firewall-rule";
    public const string WaitForArgument = "--wait-for";
    private const string Name = "PhonePad";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private static string Exe => Environment.ProcessPath!;

    public static bool FirewallRuleExists() => Netsh($"advfirewall firewall show rule name={Name}") == 0;

    /// <summary>Must run elevated. Replaces the rules with ones for this executable.</summary>
    public static int AddFirewallRules()
    {
        Netsh($"advfirewall firewall delete rule name={Name}");
        foreach (var (protocol, port) in new[] { ("TCP", Ports.Tcp), ("UDP", Ports.Udp) })
        {
            var code = Netsh($"advfirewall firewall add rule name={Name} dir=in action=allow program=\"{Exe}\" " +
                             $"protocol={protocol} localport={port} remoteip=localsubnet profile=any");
            if (code != 0) return code;
        }
        return 0;
    }

    /// <summary>Asks for administrator approval and adds the rules. False if refused or failed.</summary>
    public static bool RequestFirewallRules()
    {
        using var process = StartElevated(AddFirewallArgument);
        if (process == null) return false;
        process.WaitForExit();
        return process.ExitCode == 0;
    }

    /// <summary>Starts a copy, as privileged as this one, that takes over once this one has exited.</summary>
    /// <remarks>It runs whatever is now at the path this one was started from, so it picks up an update.</remarks>
    public static void Restart() =>
        Process.Start(new ProcessStartInfo(Exe, $"{WaitForArgument} {Environment.ProcessId}"))?.Dispose();

    /// <summary>Starts an elevated copy that takes over once this one has exited. False if refused.</summary>
    public static bool RestartElevated()
    {
        using var process = StartElevated($"{WaitForArgument} {Environment.ProcessId}");
        return process != null;
    }

    public static bool AutoStart
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(Name) is string;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue(Name, $"\"{Exe}\"");
            else key.DeleteValue(Name, false);
        }
    }

    private static Process? StartElevated(string arguments)
    {
        try
        {
            return Process.Start(new ProcessStartInfo(Exe, arguments) { UseShellExecute = true, Verb = "runas" });
        }
        catch (Win32Exception)
        {
            return null;
        }
    }

    private static int Netsh(string arguments)
    {
        using var process = Process.Start(new ProcessStartInfo("netsh", arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
        })!;
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode;
    }
}
