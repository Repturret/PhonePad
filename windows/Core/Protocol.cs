using System.Text.Json;
using System.Text.Json.Serialization;

namespace PhonePad;

public static class Ports
{
    public const int Version = 2;
    public const int Tcp = 47801;
    public const int Udp = 47800;
    public const int MaxLineBytes = 4096;
}

[JsonPolymorphic(TypeDiscriminatorPropertyName = "t")]
[JsonDerivedType(typeof(Discover), "discover")]
[JsonDerivedType(typeof(Here), "here")]
[JsonDerivedType(typeof(Hello), "hello")]
[JsonDerivedType(typeof(PairStart), "pairStart")]
[JsonDerivedType(typeof(Welcome), "welcome")]
[JsonDerivedType(typeof(PairChallenge), "pairChallenge")]
[JsonDerivedType(typeof(PairReveal), "pairReveal")]
[JsonDerivedType(typeof(PairConfirm), "pairConfirm")]
[JsonDerivedType(typeof(Paired), "paired")]
[JsonDerivedType(typeof(Error), "error")]
[JsonDerivedType(typeof(Touch), "touch")]
[JsonDerivedType(typeof(TouchCancel), "touchCancel")]
[JsonDerivedType(typeof(Ping), "ping")]
[JsonDerivedType(typeof(Pong), "pong")]
[JsonDerivedType(typeof(Config), "config")]
public abstract record Msg;

/// <summary>What the recognizer asks the PC to do; never sent over the network.</summary>
public abstract record InputAction;

public sealed record Discover(int V) : Msg;
public sealed record Here(int V, string Name, int Port, string Fp) : Msg;
public sealed record Hello(int V, string DeviceId, string Token) : Msg;
public sealed record PairStart(int V, string DeviceId, string DeviceName, string Commit) : Msg;
public sealed record Welcome(string Name) : Msg;
public sealed record PairChallenge(string Nc) : Msg;
public sealed record PairReveal(string Np) : Msg;
public sealed record PairConfirm : Msg;
public sealed record Paired(string Token) : Msg;
public sealed record Error(string Code) : Msg;
public sealed record Move(double Dx, double Dy) : InputAction;
public sealed record Scroll(double Dx, double Dy) : InputAction;
public sealed record Zoom(double D) : InputAction;
public sealed record ZoomEnd : InputAction;
public sealed record Btn(string B, bool Down) : InputAction;
public sealed record Swipe(string Dir) : InputAction;
/// <summary>Every finger down on the pad at <paramref name="Time"/> (phone clock, ms); W and H are its size in dp.</summary>
public sealed record Touch(long Time, IReadOnlyList<Finger> Fingers, double W, double H) : Msg;
public sealed record TouchCancel : Msg;
public sealed record Ping(long Id) : Msg;
public sealed record Pong(long Id) : Msg;
/// <summary>PC to phone: settings chosen on the PC that the phone has to apply.</summary>
public sealed record Config(string Orientation) : Msg;

/// <summary>A finger on the phone, in dp.</summary>
public sealed record Finger(int Id, double X, double Y);

public sealed class ProtocolException(string message) : Exception(message);

public static class Codec
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowOutOfOrderMetadataProperties = true,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
    };

    public static string Encode(Msg message) => JsonSerializer.Serialize(message, Options);

    private const int MaxFingers = 10;
    private static bool Sane(double v) => double.IsFinite(v) && Math.Abs(v) <= 100_000;

    public static Msg Decode(string line)
    {
        Msg? message;
        try { message = JsonSerializer.Deserialize<Msg>(line, Options); }
        catch (Exception e) when (e is JsonException or NotSupportedException) { throw new ProtocolException(e.Message); }

        var valid = message switch
        {
            null => false,
            Touch t => t.Time >= 0 && t.Fingers.Count <= MaxFingers && double.IsFinite(t.W) && double.IsFinite(t.H) &&
                       t.Fingers.All(f => f != null && Sane(f.X) && Sane(f.Y)) &&
                       t.Fingers.Select(f => f.Id).Distinct().Count() == t.Fingers.Count,
            _ => true,
        };
        return valid ? message! : throw new ProtocolException("invalid message");
    }
}
