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

    private static readonly string[] OrientationNames = ["자동 회전", "세로", "가로", "세로 (뒤집기)", "가로 (뒤집기)"];

    public static Form Settings(AppSettings current, Action<TranslatorSettings, string, bool, bool, double, bool> save)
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

        var orientation = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
        orientation.Items.AddRange(OrientationNames);
        orientation.SelectedIndex = Math.Max(0, Array.IndexOf(Orientations.All, current.Orientation));

        // The sliders work in tenths: 5 is 0.5x, 50 is 5.0x.
        (TrackBar Bar, Label Value) Sensitivity(double initial)
        {
            var bar = new TrackBar
            {
                Minimum = 5, Maximum = 50, TickFrequency = 5, Width = 260,
                Value = Math.Clamp((int)Math.Round(initial * 10), 5, 50),
            };
            var value = Ui.Text("");
            void Show() => value.Text = $"{bar.Value / 10.0:0.0}배";
            bar.ValueChanged += (_, _) => Show();
            Show();
            return (bar, value);
        }
        var (horizontal, horizontalValue) = Sensitivity(t.PointerSensitivity);
        var (vertical, verticalValue) = Sensitivity(t.VerticalSensitivity ?? t.PointerSensitivity);
        var tapToClick = new CheckBox { Text = "탭으로 클릭", Checked = current.TapToClick, AutoSize = true };
        var inertia = new CheckBox { Text = "스크롤 관성 (손을 떼도 잠시 더 굴러감)", Checked = current.ScrollInertia, AutoSize = true };
        // In tenths, shown as a percentage: 1 is 10%, 20 is 200%.
        var strength = new TrackBar
        {
            Minimum = 1, Maximum = 20, TickFrequency = 1, Width = 260, Enabled = current.ScrollInertia,
            Value = Math.Clamp((int)Math.Round(current.ScrollInertiaStrength * 10), 1, 20),
        };
        var strengthValue = Ui.Text("");
        void ShowStrength() => strengthValue.Text = $"{strength.Value * 10}%";
        strength.ValueChanged += (_, _) => ShowStrength();
        inertia.CheckedChanged += (_, _) => strength.Enabled = inertia.Checked;
        ShowStrength();
        var autoStart = new CheckBox { Text = "Windows 시작 시 자동 실행", Checked = SystemSetup.AutoStart, AutoSize = true };

        // Labels share one width so the controls line up.
        static Control Field(string label, params Control[] controls)
        {
            var text = Ui.Text(label);
            text.MinimumSize = new Size(TextRenderer.MeasureText("네 손가락 오른쪽", text.Font).Width + 12, 0);
            text.Margin = new Padding(3, 7, 3, 3);
            return Ui.Row([text, .. controls]);
        }

        Form form = null!;
        form = Ui.Dialog("설정",
            Field("폰 화면 방향", orientation),
            Field("좌우 감도", horizontal, horizontalValue),
            Field("위아래 감도", vertical, verticalValue),
            tapToClick,
            natural,
            inertia,
            Field("관성 세기", strength, strengthValue),
            Field("스크롤 속도", speed),
            Field("네 손가락 위", up),
            Field("네 손가락 아래", down),
            Field("네 손가락 왼쪽", left),
            Field("네 손가락 오른쪽", right),
            autoStart,
            Ui.Button("저장", () =>
            {
                save(new TranslatorSettings(natural.Checked, (double)speed.Value,
                    (SwipeAction)up.SelectedIndex, (SwipeAction)down.SelectedIndex,
                    (SwipeAction)left.SelectedIndex, (SwipeAction)right.SelectedIndex,
                    horizontal.Value / 10.0, vertical.Value / 10.0),
                    Orientations.All[orientation.SelectedIndex], tapToClick.Checked, inertia.Checked, strength.Value / 10.0, autoStart.Checked);
                form.Close();
            }));
        return form;
    }
}
