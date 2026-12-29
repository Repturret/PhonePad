using PhonePad;
using static PhonePad.MouseButton;

public class GestureRecognizerTests
{
    private bool _tapToClick = true;
    private readonly GestureRecognizer _recognizer;
    private readonly List<InputAction> _out = new();

    public GestureRecognizerTests() => _recognizer = new GestureRecognizer(() => _tapToClick);

    private static Finger F(int id, double x, double y = 100) => new(id, x, y);
    private void At(long time, params Finger[] fingers) => _out.AddRange(_recognizer.OnFrame(time, fingers));
    private void Tick(long time) => _out.AddRange(_recognizer.OnTick(time));
    private void Expect(params InputAction[] actions)
    {
        Assert.Equal(actions, _out);
        _out.Clear();
    }
    private static Btn Down(MouseButton b) => new(b == Left ? "left" : "right", true);
    private static Btn Up(MouseButton b) => new(b == Left ? "left" : "right", false);

    [Fact] public void OneFingerDragMovesAfterSlop()
    {
        At(0, F(1, 100)); At(16, F(1, 105)); At(32, F(1, 115)); At(48, F(1, 130)); At(64, F(1, 130, 110)); At(80);
        Expect(new Move(15, 0), new Move(0, 10));
    }

    [Fact] public void RestingFingerStartsMovingAfter200Ms()
    {
        At(0, F(1, 100)); At(250, F(1, 101)); At(266, F(1, 104));
        Expect(new Move(3, 0));
    }

    [Fact] public void TapPressesThenReleasesOnTick()
    {
        At(0, F(1, 100)); At(50);
        Expect(Down(Left));
        Assert.Equal(230, _recognizer.PendingReleaseAt);
        Tick(229); Expect();
        Tick(230); Expect(Up(Left));
        Assert.Null(_recognizer.PendingReleaseAt);
    }

    [Fact] public void TapThenHoldAndMoveDrags()
    {
        At(0, F(1, 100)); At(50); At(120, F(1, 100)); Tick(400); At(410, F(1, 120)); At(430, F(1, 140)); At(450);
        Expect(Down(Left), new Move(20, 0), Up(Left));
    }

    [Fact] public void DoubleTapGivesDoubleClick()
    {
        At(0, F(1, 100)); At(50); At(120, F(1, 100)); At(170); Tick(1000);
        Expect(Down(Left), Up(Left), Down(Left), Up(Left));
    }

    [Fact] public void LateSecondTouchReleasesFirst()
    {
        At(0, F(1, 100)); At(50); At(400, F(1, 100));
        Expect(Down(Left), Up(Left));
    }

    [Fact] public void TapToClickOffNoButtons()
    {
        _tapToClick = false;
        At(0, F(1, 100)); At(50); Tick(500);
        At(600, F(1, 100), F(2, 140)); At(650); Tick(900);
        Expect();
    }

    [Theory]
    [InlineData(120, Left)]
    [InlineData(340, Right)]
    public void DragPlusTouchOnASide(double clickX, MouseButton button)
    {
        At(0, F(1, 200)); At(16, F(1, 220)); At(32, F(1, 230));
        At(48, F(1, 230), F(2, clickX)); At(64, F(1, 250), F(2, clickX + 30)); At(80, F(1, 250)); At(96, F(1, 260));
        At(112);
        Expect(new Move(10, 0), Down(button), new Move(20, 0), Up(button), new Move(10, 0));
    }

    [Fact] public void HeldStillFingerAlsoAcceptsClickFinger()
    {
        At(0, F(1, 200)); At(300, F(1, 200), F(2, 300)); At(340, F(1, 200)); At(360);
        Expect(Down(Right), Up(Right));
    }

    [Fact] public void ClickFingerTwiceTwoClicks()
    {
        At(0, F(1, 200)); At(16, F(1, 220));
        At(32, F(1, 220), F(2, 100)); At(48, F(1, 220)); At(64, F(1, 220), F(2, 100)); At(80, F(1, 220)); At(96);
        Expect(Down(Left), Up(Left), Down(Left), Up(Left));
    }

    private void Holding(double clickX, MouseButton button)
    {
        At(0, F(1, 200)); At(16, F(1, 220)); At(32, F(1, 220), F(2, clickX));
        Tick(110);
        Expect(Down(button));
    }

    [Fact] public void LiftPointerWhileHoldingKeepsTheButtonAndANewFingerCarriesOn()
    {
        Holding(100, Left);
        At(48, F(2, 100)); Tick(2000);
        Expect();
        At(2016, F(2, 100), F(3, 300)); At(2032, F(2, 100), F(3, 330)); At(2048, F(2, 100));
        At(2064, F(2, 100), F(1, 60)); At(2080, F(2, 100), F(1, 60, 125));
        Expect(new Move(30, 0), new Move(0, 25));
        At(2096, F(1, 60, 125)); At(2112);
        Expect(Up(Left));
    }

    [Fact] public void ThirdFingerTakesOverWhileTheFirstStillRests()
    {
        Holding(340, Right);
        At(48, F(1, 220), F(2, 340), F(3, 50));
        At(64, F(1, 225), F(2, 340), F(3, 90));
        Expect(new Move(40, 0));
    }

    [Fact] public void RestingFingerResumesWhenTheThirdLifts()
    {
        Holding(100, Left);
        At(48, F(1, 220), F(2, 100), F(3, 300)); At(64, F(1, 220), F(2, 100));
        Expect();
        At(80, F(1, 250), F(2, 100));
        Expect(new Move(30, 0));
    }

    [Fact] public void RestingFingerDoesNotBecomeAClickWhenTheHoldEnds()
    {
        Holding(100, Left);
        At(48, F(1, 220), F(2, 100), F(3, 300)); At(64, F(1, 220), F(3, 300));
        Expect(Up(Left));
        At(80, F(1, 220), F(3, 320));
        Expect(new Move(20, 0));
        At(96, F(3, 320)); At(112, F(3, 320), F(4, 100)); Tick(200);
        Expect(Down(Left));
    }

    [Fact] public void ReleasingTheHoldWithNoFingerSteeringGoesQuiet()
    {
        Holding(100, Left);
        At(48, F(2, 100)); At(64); Tick(500);
        Expect(Up(Left));
    }

    [Fact] public void TapDragHeldByAClickFingerSurvivesLiftingTheFirstFinger()
    {
        At(0, F(1, 200)); At(50); At(120, F(1, 200)); At(140, F(1, 230)); At(160, F(1, 230), F(2, 100));
        _out.Clear();
        At(180, F(2, 100)); At(200, F(2, 100), F(3, 300)); At(216, F(2, 100), F(3, 310));
        Expect(new Move(10, 0));
        At(232, F(3, 310));
        Expect(Up(Left));
    }

    [Fact] public void ClickFingerDuringTapDragDoesNotEndTheDrag()
    {
        At(0, F(1, 200)); At(50); At(120, F(1, 200)); At(140, F(1, 230));
        _out.Clear();
        At(160, F(1, 230), F(2, 100)); At(180, F(1, 230)); At(200, F(1, 250));
        Expect(new Move(20, 0));
        At(220); Expect(Up(Left));
    }

    [Fact] public void TwoFingerTapRightClick()
    {
        At(0, F(1, 100)); At(20, F(1, 100), F(2, 140)); At(80, F(2, 140)); At(90);
        Expect(Down(Right), Up(Right));
    }

    [Fact] public void TwoFingerParallelScrolls()
    {
        At(0, F(1, 100), F(2, 160));
        At(16, F(1, 100, 120), F(2, 160, 120));
        At(32, F(1, 100, 150), F(2, 160, 150));
        At(48, F(1, 60, 150), F(2, 220, 150));
        At(64);
        Expect(new Scroll(0, 30), new Scroll(10, 0));
    }

    [Fact] public void TwoFingerApartZooms()
    {
        At(0, F(1, 200), F(2, 260));
        At(16, F(1, 190), F(2, 270));
        At(32, F(1, 170), F(2, 290));
        At(48, F(1, 170, 160), F(2, 290, 160));
        At(64);
        Expect(new Zoom(40), new ZoomEnd());
    }

    [Fact] public void LiftOneOfTwoNoJumpNoRightClick()
    {
        At(0, F(1, 100), F(2, 160)); At(16, F(1, 100, 130), F(2, 160, 130)); At(32, F(1, 100, 150), F(2, 160, 150));
        _out.Clear();
        At(48, F(2, 160, 150)); At(64, F(2, 200, 250)); At(80); Tick(500);
        Expect();
    }

    /// <summary>Two fingers scroll down once, leaving finger 1 at (100, 150) and finger 2 at (160, 150).</summary>
    private void ScrolledOnce()
    {
        At(0, F(1, 100), F(2, 160)); At(16, F(1, 100, 130), F(2, 160, 130)); At(32, F(1, 100, 150), F(2, 160, 150));
        _out.Clear();
    }

    [Fact] public void LiftingOneFingerAfterScrollingLetsTheOtherSteer()
    {
        ScrolledOnce();
        At(48, F(2, 160, 150)); At(64, F(2, 162, 151));
        Expect();
        At(80, F(2, 190, 150)); At(96, F(2, 200, 150)); At(112); Tick(600);
        Expect(new Move(10, 0));
    }

    [Fact] public void PuttingTheSecondFingerBackBeforeSteeringScrollsAgain()
    {
        ScrolledOnce();
        At(48, F(2, 160, 150)); At(64, F(1, 100, 150), F(2, 160, 150)); At(80, F(1, 100, 170), F(2, 160, 170));
        Expect(new Scroll(0, 20));
    }

    [Fact] public void ASecondFingerClicksOnceTheOneLeftIsSteering()
    {
        ScrolledOnce();
        At(48, F(2, 160, 150)); At(64, F(2, 200, 150));
        At(80, F(2, 200, 150), F(3, 60)); Tick(200);
        Expect(Down(Left));
    }

    [Fact] public void FourFingerSwipeFiresOnce()
    {
        At(0, F(1, 100, 400), F(2, 160, 400), F(3, 220, 400), F(4, 280, 400));
        for (var i = 1; i <= 10; i++)
            At(i * 16, F(1, 100, 400 - i * 20), F(2, 160, 400 - i * 20), F(3, 220, 400 - i * 20), F(4, 280, 400 - i * 20));
        At(200);
        Expect(new Swipe("up"));
    }

    [Fact] public void FourFingersArrivingOneByOneSwipeSideways()
    {
        At(0, F(1, 100)); At(10, F(1, 100), F(2, 160)); At(20, F(1, 100), F(2, 160), F(3, 220));
        At(30, F(1, 100), F(2, 160), F(3, 220), F(4, 280));
        At(46, F(1, 20), F(2, 80), F(3, 140), F(4, 200)); At(60);
        Expect(new Swipe("left"));
    }

    private void Three(long time, double y) => At(time, F(1, 220, y), F(2, 100, y), F(3, 300, y));

    [Fact] public void ThreeFingersScroll()
    {
        Three(0, 100); Three(16, 120); Three(32, 150); Three(48, 250); At(64);
        Expect(new Scroll(0, 30), new Scroll(0, 100));
    }

    [Fact] public void AddingTwoFingersWhileDraggingTurnsIntoTheWheelWithoutClicking()
    {
        At(0, F(1, 200)); At(16, F(1, 220));
        At(32, F(1, 220), F(2, 100)); At(62, F(1, 220), F(2, 100), F(3, 300));
        Three(78, 120); Three(94, 150); Tick(500);
        Expect(new Scroll(0, 30));
    }

    [Fact] public void ReturningToOneFingerMovesTheCursorAgain()
    {
        At(0, F(1, 200)); At(16, F(1, 220)); Three(32, 100); Three(48, 130); Three(64, 160);
        _out.Clear();
        At(80, F(1, 220, 160), F(2, 100, 160)); At(96, F(1, 220, 160)); At(112, F(1, 222, 161));
        Expect();
        At(128, F(1, 250, 160)); At(144, F(1, 260, 160));
        Expect(new Move(10, 0));
        At(160, F(1, 260, 160), F(2, 100)); Tick(240);
        Expect(Down(Left));
    }

    [Fact] public void TheWheelReleasesATapDrag()
    {
        At(0, F(1, 200)); At(50); At(120, F(1, 200)); At(140, F(1, 230));
        _out.Clear();
        At(160, F(1, 230), F(2, 100), F(3, 300));
        Expect(Up(Left));
    }

    [Fact] public void ClickFingerPressesAfterAShortWaitForAThirdFinger()
    {
        At(0, F(1, 200)); At(16, F(1, 220)); At(32, F(1, 220), F(2, 100)); At(48, F(1, 240), F(2, 100));
        Expect();
        Assert.Equal(102, _recognizer.NextDueAt);
        Tick(101); Expect();
        Tick(102); Expect(Down(Left), new Move(20, 0));
        Assert.Null(_recognizer.NextDueAt);
    }

    [Fact] public void CancelBeforeThePressDoesNotClick()
    {
        At(0, F(1, 200)); At(16, F(1, 220)); At(32, F(1, 220), F(2, 100));
        _out.AddRange(_recognizer.Cancel());
        Tick(500);
        Expect();
    }

    [Fact] public void CancelDuringDragReleasesButton()
    {
        At(0, F(1, 100)); At(50); At(120, F(1, 100));
        _out.Clear();
        _out.AddRange(_recognizer.Cancel());
        Expect(Up(Left));
        Assert.Empty(_recognizer.Cancel());
    }

    [Fact] public void CancelDuringTouchNoClick()
    {
        At(0, F(1, 100));
        _out.AddRange(_recognizer.Cancel());
        Tick(500);
        Expect();
    }

    [Fact] public void CancelWhileClickFingerHeldReleasesIt()
    {
        At(0, F(1, 200)); At(16, F(1, 220)); At(32, F(1, 220), F(2, 300));
        Tick(110);
        _out.Clear();
        _out.AddRange(_recognizer.Cancel());
        Expect(Up(Right));
    }
}

public class ScrollInertiaTests
{
    private double _inertia = 1;
    private readonly GestureRecognizer _recognizer;
    private readonly List<InputAction> _out = new();

    public ScrollInertiaTests() => _recognizer = new GestureRecognizer(() => true, () => _inertia);

    private void At(long time, params Finger[] fingers) => _out.AddRange(_recognizer.OnFrame(time, fingers));
    private void Two(long time, double y) => At(time, new Finger(1, 100, y), new Finger(2, 160, y));
    private void Three(long time, double y) => At(time, new Finger(1, 100, y), new Finger(2, 160, y), new Finger(3, 220, y));

    /// <summary>Scrolls down by 10 dp every 16 ms; the fingers lift at 80 ms.</summary>
    private void Flick()
    {
        Two(0, 100); Two(16, 120); Two(32, 130); Two(48, 140); Two(64, 150); At(80);
        _out.Clear();
    }

    private List<InputAction> Coast()
    {
        var steps = new List<InputAction>();
        for (var i = 0; i < 500 && _recognizer.NextDueAt is { } at; i++) steps.AddRange(_recognizer.OnTick(at));
        return steps;
    }

    [Fact] public void LiftingDuringAScrollCoastsAndSlowsToAStop()
    {
        Flick();
        var steps = Coast().Cast<Scroll>().ToList();
        Assert.Null(_recognizer.NextDueAt);
        Assert.InRange(steps.Count, 20, 200);
        Assert.InRange(steps[0].Dy, 8, 11);
        Assert.All(steps, s => Assert.Equal(0, s.Dx));
        Assert.Equal(steps.Select(s => s.Dy).OrderDescending(), steps.Select(s => s.Dy));
        Assert.InRange(steps.Sum(s => s.Dy), 120, 260);
    }

    [Fact] public void HalfTheStrengthCoastsAboutHalfAsFar()
    {
        double Distance(double strength)
        {
            _inertia = strength;
            Flick();
            return Coast().Cast<Scroll>().Sum(s => s.Dy);
        }
        Assert.InRange(Distance(0.5) / Distance(1), 0.4, 0.6);
    }

    [Fact] public void TurnedOffNothingCoasts()
    {
        _inertia = 0;
        Flick();
        Assert.Null(_recognizer.NextDueAt);
    }

    [Fact] public void FingersThatStoppedBeforeLiftingDoNotCoast()
    {
        Two(0, 100); Two(16, 120); Two(32, 150); At(300);
        Assert.Null(_recognizer.NextDueAt);
    }

    [Fact] public void TheWheelCoastsToo()
    {
        Three(0, 100); Three(16, 120); Three(32, 130); Three(48, 140); At(64);
        _out.Clear();
        Assert.NotEmpty(Coast());
    }

    [Fact] public void ATouchStopsTheCoastAndDoesNotClick()
    {
        Flick();
        At(500, new Finger(5, 50, 50)); At(550);
        Assert.Null(_recognizer.NextDueAt);
        Assert.Empty(_out.OfType<Btn>());
        At(900, new Finger(6, 50, 50)); At(950);
        Assert.Contains(new Btn("left", true), _out);
    }

    [Fact] public void CancelStopsTheCoast()
    {
        Flick();
        _recognizer.Cancel();
        Assert.Null(_recognizer.NextDueAt);
    }
}
