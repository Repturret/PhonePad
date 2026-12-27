namespace PhonePad.App;

/// <summary>Pairing mode and the code confirmation dialog. Called from server threads.</summary>
internal sealed class PairingUi(Control ui) : IPairingUi
{
    private long _openUntil;
    private Form? _waiting;

    public bool IsPairingOpen => Environment.TickCount64 < Interlocked.Read(ref _openUntil);

    /// <summary>UI thread only.</summary>
    public void OpenPairing()
    {
        Interlocked.Exchange(ref _openUntil, Environment.TickCount64 + 120_000);
        _waiting?.Close();
        _waiting = Ui.Dialog("새 기기 페어링",
            Ui.Text($"2분 안에 폰의 PhonePad에서 '{Environment.MachineName}'을(를) 선택하세요."));
        _waiting.Show();
    }

    public void ClosePairing()
    {
        Interlocked.Exchange(ref _openUntil, 0);
        ui.BeginInvoke(() => _waiting?.Close());
    }

    public void PairingAborted() => ui.BeginInvoke(() =>
    {
        _waiting?.Close();
        _waiting = Ui.Dialog("페어링 중단",
            Ui.Text("페어링이 끝까지 진행되지 않아 페어링 모드를 닫았습니다.\n직접 취소한 것이 아니라면 네트워크를 확인하고, 다시 하려면 트레이에서 '새 기기 페어링'을 누르세요."));
        _waiting.Show();
    });

    public Task<bool> ConfirmAsync(string deviceName, string code, CancellationToken ct)
    {
        var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        ui.BeginInvoke(() =>
        {
            if (ct.IsCancellationRequested) return;
            _waiting?.Close();
            Form form = null!;
            void Answer(bool accepted)
            {
                answer.TrySetResult(accepted);
                form.Close();
            }
            var cancel = Ui.Button("취소", () => Answer(false));
            form = Ui.Dialog("페어링 확인",
                Ui.Text($"'{deviceName}'을(를) 연결합니다.\n폰에 같은 숫자가 보일 때만 허용하세요."),
                Ui.Text(code, 28),
                Ui.Row(Ui.Button("허용", () => Answer(true)), cancel));
            form.CancelButton = cancel;
            // Enter must not approve a device by accident.
            form.ActiveControl = cancel;
            var registration = ct.Register(() => ui.BeginInvoke(form.Close));
            form.FormClosed += (_, _) =>
            {
                registration.Dispose();
                answer.TrySetResult(false);
            };
            form.Show();
        });
        return answer.Task.WaitAsync(ct);
    }
}
