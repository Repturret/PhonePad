using PhonePad;

public class TranslatorTests
{
    private readonly FakeSink _sink = new();
    private TranslatorSettings _settings = TranslatorSettings.Default;
    private InputTranslator New() => new(_sink, () => _settings);

    [Fact]
    public void SubPixelMovesAccumulate()
    {
        var t = New();
        for (var i = 0; i < 5; i++) t.Apply(new Move(0.4, 0));
        var total = _sink.Calls.Sum(c => int.Parse(c.Split(' ')[1]));
        Assert.Equal(2, total);
    }

    [Fact]
    public void HugeMoveIsClamped()
    {
        New().Apply(new Move(1e300, -1e300));
        Assert.Equal(new[] { "move 10000 -10000" }, _sink.Calls);
    }

    [Fact]
    public void NaturalScrollFollowsFingers()
    {
        New().Apply(new Scroll(0, -40));
        New().Apply(new Scroll(-40, 0));
        Assert.Equal(new[] { "wheel -120 v", "wheel 120 h" }, _sink.Calls);
    }

    [Fact]
    public void ReverseScrollAndSpeed()
    {
        _settings = _settings with { NaturalScroll = false, ScrollSpeed = 2 };
        New().Apply(new Scroll(0, -40));
        Assert.Equal(new[] { "wheel 240 v" }, _sink.Calls);
    }

    [Fact]
    public void ZoomSendsWholeNotchesOnly()
    {
        var t = New();
        t.Apply(new Zoom(39));
        Assert.Empty(_sink.Calls);
        t.Apply(new Zoom(1));
        Assert.Equal(new[] { "ctrlwheel 120" }, _sink.Calls);
        t.Apply(new Zoom(39));
        t.Apply(new ZoomEnd());
        t.Apply(new Zoom(-39));
        Assert.Single(_sink.Calls);
        t.Apply(new Zoom(-81));
        Assert.Equal(new[] { "ctrlwheel 120", "ctrlwheel -120", "ctrlwheel -120", "ctrlwheel -120" }, _sink.Calls);
    }

    [Theory]
    [InlineData("up", "chord 5B+09")]
    [InlineData("down", "chord 5B+44")]
    [InlineData("left", "chord 12+10+09")]
    [InlineData("right", "chord 12+09")]
    public void DefaultSwipes(string dir, string expected)
    {
        New().Apply(new Swipe(dir));
        Assert.Equal(new[] { expected }, _sink.Calls);
    }

    [Fact]
    public void SwipeNoneDoesNothing()
    {
        _settings = _settings with { Up = SwipeAction.None };
        New().Apply(new Swipe("up"));
        Assert.Empty(_sink.Calls);
    }

    [Fact]
    public void ReleaseAllLiftsHeldButtonsOnce()
    {
        var t = New();
        t.Apply(new Btn("left", true));
        t.ReleaseAll();
        t.ReleaseAll();
        Assert.Equal(new[] { "button Left down", "button Left up" }, _sink.Calls);
    }

    [Fact]
    public void ReleaseWithoutPressIsIgnored()
    {
        New().Apply(new Btn("left", false));
        Assert.Empty(_sink.Calls);
    }
}

public class SensitivityTests
{
    [Fact]
    public void PointerSensitivityScalesMovesOnly()
    {
        var sink = new FakeSink();
        var t = new InputTranslator(sink, () => TranslatorSettings.Default with { PointerSensitivity = 2.5 });
        t.Apply(new Move(4, -2));
        t.Apply(new Scroll(0, -40));
        Assert.Equal(new[] { "move 10 -5", "wheel -120 v" }, sink.Calls);
    }
}

public class AxisSensitivityTests
{
    private static string[] Move10(TranslatorSettings settings)
    {
        var sink = new FakeSink();
        new InputTranslator(sink, () => settings).Apply(new Move(10, 10));
        return sink.Calls;
    }

    [Fact]
    public void VerticalHasItsOwnScale() => Assert.Equal(new[] { "move 15 40" },
        Move10(TranslatorSettings.Default with { PointerSensitivity = 1.5, VerticalSensitivity = 4 }));

    [Fact]
    public void WithoutAVerticalValueBothFollowTheHorizontalOne() => Assert.Equal(new[] { "move 20 20" },
        Move10(TranslatorSettings.Default with { PointerSensitivity = 2 }));
}
