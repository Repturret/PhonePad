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
        Assert.True(lines.Length >= 18);
        foreach (var line in lines)
        {
            var back = Codec.Encode(Codec.Decode(line));
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(line), JsonNode.Parse(back)), $"{line} -> {back}");
            Assert.DoesNotContain('\n', back);
        }
    }

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("""{"dx":1,"dy":1}""")]
    [InlineData("""{"t":"nope"}""")]
    [InlineData("""{"t":"move","dx":"a","dy":0}""")]
    [InlineData("""{"t":"move","dx":1e999,"dy":0}""")]
    [InlineData("""{"t":"move","dx":1}""")]
    [InlineData("""{"t":"hello","v":1,"deviceId":"d","token":null}""")]
    [InlineData("""{"t":"btn","b":"middle","down":true}""")]
    [InlineData("""{"t":"swipe","dir":"north"}""")]
    public void BadLinesThrow(string line) => Assert.Throws<ProtocolException>(() => Codec.Decode(line));

    [Fact]
    public void TypeFieldMayComeLast() => Assert.Equal(new Ping(3), Codec.Decode("""{"id":3,"t":"ping"}"""));
}
