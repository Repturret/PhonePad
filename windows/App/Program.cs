using System.Diagnostics;
using System.Net.Sockets;

namespace PhonePad.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args is [SystemSetup.AddFirewallArgument]) return SystemSetup.AddFirewallRules();
        if (args is ["--check-input"]) return SendInputSink.SelfCheck() ? 0 : 1;
        if (args is [SystemSetup.WaitForArgument, var id] && int.TryParse(id, out var pid)) WaitFor(pid);

        using var single = new Mutex(true, "PhonePad.SingleInstance", out var first);
        if (!first)
        {
            MessageBox.Show("PhonePad가 이미 실행 중입니다.", "PhonePad");
            return 0;
        }

        ApplicationConfiguration.Initialize();
        try
        {
            Application.Run(new TrayContext());
        }
        catch (SocketException)
        {
            MessageBox.Show($"포트 {Ports.Tcp} 또는 {Ports.Udp}를 다른 프로그램이 사용 중이라 시작할 수 없습니다.",
                "PhonePad", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
        return 0;
    }

    private static void WaitFor(int pid)
    {
        try
        {
            using var previous = Process.GetProcessById(pid);
            previous.WaitForExit(10_000);
        }
        catch (ArgumentException)
        {
            // Already gone.
        }
    }
}
