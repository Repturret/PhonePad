using System.Net.Sockets;
using System.Security.Cryptography;

namespace PhonePad.App;

internal sealed class TrayContext : ApplicationContext
{
    private static readonly string Data = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PhonePad");
    private static string SettingsPath => Path.Combine(Data, "settings.json");

    private readonly Control _ui = new();
    private readonly FileLog _log = new(Path.Combine(Data, "log.txt"));
    private readonly CancellationTokenSource _stop = new();
    private readonly NotifyIcon _icon;
    private readonly ToolStripMenuItem _status = new("연결된 기기 없음") { Enabled = false };
    private readonly InputTranslator _translator;
    private readonly PairingUi _pairing;
    private readonly DeviceStore _store;
    private readonly Server _server;
    private readonly Task[] _running;
    private AppSettings _settings;
    private Form? _devices, _options;

    /// <summary>Throws <see cref="SocketException"/> when a port is taken.</summary>
    public TrayContext()
    {
        _ = _ui.Handle;
        _settings = SettingsStore.Load(SettingsPath);
        EnsureFirewall();

        var cert = LoadCertificate();
        _store = new DeviceStore(Path.Combine(Data, "devices.json"));
        _pairing = new PairingUi(_ui);
        _translator = new InputTranslator(new SendInputSink(), () => _settings.Translator);
        _server = new Server(cert, _store, _pairing, _translator, Environment.MachineName,
            config: () => new Config(_settings.Orientation), log: _log.Write, tapToClick: () => _settings.TapToClick,
            scrollInertia: () => _settings.ScrollInertia ? _settings.ScrollInertiaStrength : 0);
        _server.ConnectedDeviceChanged += name => _ui.BeginInvoke(() => ShowStatus(name));
        _log.Write("PC 프로그램 시작");
        _running =
        [
            _server.RunAsync(_stop.Token),
            new Discovery(Environment.MachineName, Certificates.Fingerprint(cert), Ports.Tcp).RunAsync(_stop.Token),
        ];

        var menu = new ContextMenuStrip();
        menu.Items.Add(_status);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("새 기기 페어링", null, (_, _) => _pairing.OpenPairing());
        menu.Items.Add("등록 기기", null, (_, _) => Show(ref _devices, () => Dialogs.Devices(_store, _server)));
        menu.Items.Add("설정", null, (_, _) => ShowSettings());
        menu.Items.Add("연결 기록 열기", null, (_, _) => OpenLog());
        menu.Items.Add("방화벽 허용 다시 설정", null, (_, _) => AddFirewallRules());
        menu.Items.Add("다시 시작", null, (_, _) => { SystemSetup.Restart(); Exit(); });
        if (!Environment.IsPrivilegedProcess)
            menu.Items.Add("관리자로 다시 시작", null, (_, _) => { if (SystemSetup.RestartElevated()) Exit(); });
        menu.Items.Add("종료", null, (_, _) => Exit());

        _icon = new NotifyIcon { Icon = TrayIcon(), Text = "PhonePad", ContextMenuStrip = menu, Visible = true };
        _icon.DoubleClick += (_, _) => ShowSettings();
        if (_store.List().Count == 0) _pairing.OpenPairing();
    }

    private static System.Security.Cryptography.X509Certificates.X509Certificate2 LoadCertificate()
    {
        var path = Path.Combine(Data, "cert.bin");
        try
        {
            if (File.Exists(path))
                return Certificates.Load(ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser));
        }
        catch (CryptographicException)
        {
            // Unreadable key: make a new one. Phones will have to pair again.
        }
        var pfx = Certificates.CreatePfx();
        Directory.CreateDirectory(Data);
        File.WriteAllBytes(path, ProtectedData.Protect(pfx, null, DataProtectionScope.CurrentUser));
        return Certificates.Load(pfx);
    }

    private static Icon TrayIcon()
    {
        using var stream = typeof(TrayContext).Assembly.GetManifestResourceStream("app.ico")!;
        return new Icon(stream, SystemInformation.SmallIconSize);
    }

    /// <summary>Runs before listening, so Windows never shows its own prompt and creates a block rule.</summary>
    private void EnsureFirewall()
    {
        if (_settings.FirewallRuleFor == Environment.ProcessPath && SystemSetup.FirewallRuleExists()) return;
        var choice = MessageBox.Show(
            "폰에서 접속할 수 있도록 Windows 방화벽에 PhonePad 허용 규칙을 추가합니다.\n" +
            "같은 네트워크(서브넷)에서의 접속만 허용하며, 관리자 승인이 필요합니다. 추가할까요?",
            "PhonePad", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (choice == DialogResult.Yes) AddFirewallRules();
    }

    private void AddFirewallRules()
    {
        if (SystemSetup.RequestFirewallRules())
        {
            _settings = _settings with { FirewallRuleFor = Environment.ProcessPath };
            SettingsStore.Save(SettingsPath, _settings);
        }
        else
        {
            MessageBox.Show("방화벽 규칙을 추가하지 못했습니다. 트레이 메뉴의 '방화벽 허용 다시 설정'으로 다시 시도할 수 있습니다.",
                "PhonePad", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void ShowSettings() => Show(ref _options, () => Dialogs.Settings(_settings, Save));

    private void OpenLog()
    {
        if (!File.Exists(_log.Path)) _log.Write("기록 시작");
        System.Diagnostics.Process.Start("notepad.exe", $"\"{_log.Path}\"");
    }

    private void Save(TranslatorSettings translator, string orientation, bool tapToClick, bool inertia, double inertiaStrength, bool autoStart)
    {
        _settings = _settings with { Translator = translator, Orientation = orientation, TapToClick = tapToClick, ScrollInertia = inertia, ScrollInertiaStrength = inertiaStrength };
        SettingsStore.Save(SettingsPath, _settings);
        SystemSetup.AutoStart = autoStart;
        _ = _server.PushConfigAsync();
    }

    private void ShowStatus(string? name)
    {
        _status.Text = name == null ? "연결된 기기 없음" : $"연결됨: {name}";
        _icon.Text = name == null ? "PhonePad" : "PhonePad - 연결됨";
    }

    private static void Show(ref Form? open, Func<Form> create)
    {
        if (open is not { IsDisposed: false }) open = create();
        open.Show();
        open.Activate();
    }

    private void Exit()
    {
        _stop.Cancel();
        // Sessions release held buttons as they unwind.
        Task.WaitAll(_running, TimeSpan.FromSeconds(2));
        _translator.ReleaseAll();
        _icon.Visible = false;
        _icon.Dispose();
        ExitThread();
    }
}
