using System.Text.Json.Nodes;
using PhonePad;

public class PairingCodeTests
{
    [Fact]
    public void MatchesSharedVector()
    {
        var v = JsonNode.Parse(File.ReadAllText(Repo.Protocol("pairing-vector.json")))!;
        byte[] Hex(string k) => Convert.FromHexString((string)v[k]!);
        Assert.Equal((string)v["code"]!, PairingCode.Compute(Hex("fp"), Hex("np"), Hex("nc")));
        Assert.Equal(Hex("commit"), PairingCode.Commit(Hex("np")));
    }
}
