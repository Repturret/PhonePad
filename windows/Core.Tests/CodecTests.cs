using System.Text.Json.Nodes;
using PhonePad;

public static class Repo
{
    public static string Protocol(string file)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(dir.FullName, "protocol"))) dir = dir.Parent!;
        return Path.Combine(dir.FullName, "protocol", file);
    }
}

public class CodecTests
{
    [Fact]
    public void EverySampleLineRoundTrips()
    {
        var lines = File.ReadAllLines(Repo.Protocol("messages.jsonl")).Where(l => l.Length > 0).ToArray();
        Assert.True(lines.Length >= 16);
        foreach (var line in lines)
        {
            var back = Codec.Encode(Codec.Decode(line));
            if (!JsonNode.DeepEquals(JsonNode.Parse(line), JsonNode.Parse(back))) Assert.Fail($"{line} -> {back}");
            Assert.DoesNotContain('\n', back);
        }
    }

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("""{"dx":1,"dy":1}""")]
    [InlineData("""{"t":"nope"}""")]
    [InlineData("""{"t":"move","dx":1,"dy":1}""")]
    [InlineData("""{"t":"touch","time":1,"w":1,"h":1}""")]
    [InlineData("""{"t":"touch","time":1,"fingers":[null],"w":1,"h":1}""")]
    [InlineData("""{"t":"touch","time":1,"fingers":[{"id":1,"x":1e999,"y":0}],"w":1,"h":1}""")]
    [InlineData("""{"t":"touch","time":1,"fingers":[{"id":1,"x":0,"y":0},{"id":1,"x":1,"y":1}],"w":1,"h":1}""")]
    [InlineData("""{"t":"touch","time":-1,"fingers":[],"w":1,"h":1}""")]
    [InlineData("""{"t":"hello","v":1,"deviceId":"d","token":null}""")]
    public void BadLinesThrow(string line) => Assert.Throws<ProtocolException>(() => Codec.Decode(line));

    [Fact]
    public void TypeFieldMayComeLast() => Assert.Equal(new Ping(3), Codec.Decode("""{"id":3,"t":"ping"}"""));
}
