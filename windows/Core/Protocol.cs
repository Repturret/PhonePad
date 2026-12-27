using System.Text.Json;
using System.Text.Json.Serialization;

namespace PhonePad;

public static class Ports
{
    public const int Version = 1;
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
[JsonDerivedType(typeof(Move), "move")]
[JsonDerivedType(typeof(Scroll), "scroll")]
[JsonDerivedType(typeof(Zoom), "zoom")]
[JsonDerivedType(typeof(ZoomEnd), "zoomEnd")]
[JsonDerivedType(typeof(Btn), "btn")]
[JsonDerivedType(typeof(Swipe), "swipe")]
[JsonDerivedType(typeof(Ping), "ping")]
[JsonDerivedType(typeof(Pong), "pong")]
[JsonDerivedType(typeof(Config), "config")]
public abstract record Msg;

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
public sealed record Move(double Dx, double Dy) : Msg;
public sealed record Scroll(double Dx, double Dy) : Msg;
public sealed record Zoom(double D) : Msg;
public sealed record ZoomEnd : Msg;
public sealed record Btn(string B, bool Down) : Msg;
public sealed record Swipe(string Dir) : Msg;
public sealed record Ping(long Id) : Msg;
public sealed record Pong(long Id) : Msg;
/// <summary>PC to phone: settings chosen on the PC that the phone has to apply.</summary>
public sealed record Config(string Orientation) : Msg;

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

    public static Msg Decode(string line)
    {
        Msg? message;
        try { message = JsonSerializer.Deserialize<Msg>(line, Options); }
        catch (Exception e) when (e is JsonException or NotSupportedException) { throw new ProtocolException(e.Message); }

        var valid = message switch
        {
            null => false,
            Move m => double.IsFinite(m.Dx) && double.IsFinite(m.Dy),
            Scroll s => double.IsFinite(s.Dx) && double.IsFinite(s.Dy),
            Zoom z => double.IsFinite(z.D),
            Btn b => b.B is "left" or "right",
            Swipe s => s.Dir is "up" or "down" or "left" or "right",
            _ => true,
        };
        return valid ? message! : throw new ProtocolException("invalid message");
    }
}
