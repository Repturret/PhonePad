namespace PhonePad.App;

internal static class Dialogs
{
    private sealed record Item(Device Device)
    {
        public override string ToString() => $"{Device.Name}  ({Device.Id[..Math.Min(8, Device.Id.Length)]})";
    }

    public static Form Devices(DeviceStore store, Server server)
    {
        var list = new ListBox { Width = 320, Height = 160 };
        void Refresh()
        {
            list.Items.Clear();
            foreach (var device in store.List()) list.Items.Add(new Item(device));
        }
        Refresh();
        return Ui.Dialog("등록 기기", list, Ui.Button("삭제", () =>
        {
            if (list.SelectedItem is not Item item) return;
            // Forget first so the dropped phone cannot reconnect in between.
            store.Remove(item.Device.Id);
            server.Disconnect(item.Device.Id);
            Refresh();
        }));
    }

    private static readonly string[] SwipeNames = ["작업 보기", "바탕 화면", "다음 앱", "이전 앱", "없음"];

    public static Form Settings(AppSettings current, Action<TranslatorSettings, bool> save)
    {
        var t = current.Translator;
        var natural = new CheckBox { Text = "자연스러운 스크롤 (손가락 방향을 따라감)", Checked = t.NaturalScroll, AutoSize = true };
        var speed = new NumericUpDown
        {
            Minimum = 0.25m, Maximum = 3, Increment = 0.25m, DecimalPlaces = 2, Value = (decimal)t.ScrollSpeed, Width = 70,
        };

        ComboBox Swipe(SwipeAction value)
        {
            var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
            box.Items.AddRange(SwipeNames);
            box.SelectedIndex = (int)value;
            return box;
        }
        var (up, down, left, right) = (Swipe(t.Up), Swipe(t.Down), Swipe(t.Left), Swipe(t.Right));
        var autoStart = new CheckBox { Text = "Windows 시작 시 자동 실행", Checked = SystemSetup.AutoStart, AutoSize = true };

        Form form = null!;
        form = Ui.Dialog("설정",
            natural,
            Ui.Row(Ui.Text("스크롤 속도"), speed),
            Ui.Row(Ui.Text("세 손가락 위"), up),
            Ui.Row(Ui.Text("세 손가락 아래"), down),
            Ui.Row(Ui.Text("세 손가락 왼쪽"), left),
            Ui.Row(Ui.Text("세 손가락 오른쪽"), right),
            autoStart,
            Ui.Button("저장", () =>
            {
                save(new TranslatorSettings(natural.Checked, (double)speed.Value,
                    (SwipeAction)up.SelectedIndex, (SwipeAction)down.SelectedIndex,
                    (SwipeAction)left.SelectedIndex, (SwipeAction)right.SelectedIndex), autoStart.Checked);
                form.Close();
            }));
        return form;
    }
}
