using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PhonePad;

public sealed record Device(string Id, string Name, string TokenHash);

/// <summary>Paired phones. Only token hashes are written to disk. Thread-safe.</summary>
public sealed class DeviceStore
{
    private readonly object _gate = new();
    private readonly string _path;
    private readonly List<Device> _devices = new();

    public DeviceStore(string path)
    {
        _path = path;
        try
        {
            if (File.Exists(path))
                _devices.AddRange(JsonSerializer.Deserialize<List<Device>>(File.ReadAllText(path)) ?? []);
        }
        catch (JsonException) { }
    }

    public string Issue(string deviceId, string name)
    {
        var token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        lock (_gate)
        {
            _devices.RemoveAll(d => d.Id == deviceId);
            _devices.Add(new Device(deviceId, name, Hash(token)));
            Save();
        }
        return token;
    }

    public bool Verify(string deviceId, string token)
    {
        var hash = Encoding.ASCII.GetBytes(Hash(token));
        lock (_gate)
            return _devices.Any(d => d.Id == deviceId &&
                CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(d.TokenHash ?? ""), hash));
    }

    public IReadOnlyList<Device> List()
    {
        lock (_gate) return _devices.ToArray();
    }

    public void Remove(string deviceId)
    {
        lock (_gate)
        {
            _devices.RemoveAll(d => d.Id == deviceId);
            Save();
        }
    }

    private static string Hash(string token) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private void Save()
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(_path))!;
        Directory.CreateDirectory(directory);
        File.WriteAllText(_path + ".tmp", JsonSerializer.Serialize(_devices));
        File.Move(_path + ".tmp", _path, true);
    }
}
