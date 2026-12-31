using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace protectZ.agent;

/// <summary>
/// Events that protectZ has not confirmed yet, in an encrypted file that survives a restart. Each event gets the next
/// number when it is stored. When the queue is full it takes no more, and <see cref="Overflowed"/> asks for a full
/// comparison once there is room: nothing is dropped silently.
/// </summary>
public sealed class EventBacklog : IDisposable
{
    private const int NonceSize = 12, TagSize = 16, HeaderSize = 4 + 8 + NonceSize + TagSize;
    private const int MaxRecord = 64 * 1024;
    private const long CompactAfter = 8 * 1024 * 1024;

    private readonly Lock _lock = new();
    private readonly string _path, _confirmedPath, _overflowPath;
    private readonly int _capacity;
    private readonly AesGcm _cipher;
    private readonly Queue<FileEvent> _waiting = new();
    private FileStream _file;
    private long _last, _confirmed;
    private int _stored; // Records in the file, with confirmed ones.

    public EventBacklog(string directory, int capacity)
    {
        (_path, _confirmedPath, _overflowPath, _capacity) = (Path.Combine(directory, "queue"), Path.Combine(directory, "queue.confirmed"), Path.Combine(directory, "queue.overflow"), capacity);
        var keyPath = Path.Combine(directory, "queue.key");
        var key = SecretFiles.Read(keyPath);
        if (key is null) SecretFiles.Write(keyPath, key = RandomNumberGenerator.GetBytes(32));
        _cipher = new AesGcm(key, TagSize);
        CryptographicOperations.ZeroMemory(key);
        if (SecretFiles.Read(_confirmedPath) is { } confirmed) _confirmed = long.Parse(Encoding.ASCII.GetString(confirmed), CultureInfo.InvariantCulture);
        _last = _confirmed;
        _file = SecretFiles.Create(_path, FileMode.OpenOrCreate);
        Load();
    }

    public int Count { get { lock (_lock) return _waiting.Count; } }

    /// <summary>Events were refused because the queue was full. It stays set over a restart until a full comparison has been stored.</summary>
    public bool Overflowed => File.Exists(_overflowPath);

    public void ClearOverflow() => File.Delete(_overflowPath);

    /// <summary>Forgets everything and counts from 1 again, after the agent was enrolled anew.</summary>
    public static void Delete(string directory)
    {
        foreach (var name in new[] { "queue", "queue.confirmed", "queue.overflow", "queue.key" }) File.Delete(Path.Combine(directory, name));
    }

    /// <summary>Returns when the events are on the disk. False if they did not fit; then none was stored.</summary>
    public bool Add(IReadOnlyCollection<FileEvent> events)
    {
        if (events.Count == 0) return true;
        lock (_lock)
        {
            if (_waiting.Count + events.Count > _capacity)
            {
                if (!Overflowed) SecretFiles.Write(_overflowPath, []);
                return false;
            }
            _file.Position = _file.Length;
            foreach (var e in events)
            {
                var numbered = e with { Sequence = ++_last };
                Write(_file, numbered);
                _waiting.Enqueue(numbered);
                _stored++;
            }
            _file.Flush(flushToDisk: true);
            return true;
        }
    }

    /// <summary>The oldest events, which stay in the queue.</summary>
    /// <param name="count">At most this many.</param>
    /// <param name="maxBytes">And about this much as JSON, in which a character can take 6 bytes. At least one event.</param>
    public IReadOnlyList<FileEvent> Peek(int count, int maxBytes = int.MaxValue)
    {
        lock (_lock)
        {
            var events = new List<FileEvent>();
            long bytes = 0;
            foreach (var e in _waiting)
            {
                bytes += 500 + 6L * (e.Path?.Length ?? 0);
                if (events.Count == count || (events.Count > 0 && bytes > maxBytes)) break;
                events.Add(e);
            }
            return events;
        }
    }

    public void Confirm(long through)
    {
        lock (_lock)
        {
            if (through <= _confirmed) return;
            // More than was sent would make later events look old. That cannot come from protectZ as it is built.
            _confirmed = Math.Min(through, _last);
            SecretFiles.Write(_confirmedPath, Encoding.ASCII.GetBytes(_confirmed.ToString(CultureInfo.InvariantCulture)));
            while (_waiting.TryPeek(out var first) && first.Sequence <= _confirmed) _waiting.Dequeue();
            if (_waiting.Count == 0)
            {
                _file.SetLength(0);
                _stored = 0;
            }
            // Only when most of it is confirmed: writing the file anew costs as much as what is left.
            else if (_file.Length > CompactAfter && _waiting.Count < _stored / 2) Compact();
        }
    }

    private void Compact()
    {
        _stored = _waiting.Count;
        _file.Dispose();
        var temporary = _path + ".new";
        File.Delete(temporary);
        using (var file = SecretFiles.Create(temporary, FileMode.CreateNew))
        {
            foreach (var e in _waiting) Write(file, e);
            file.Flush(flushToDisk: true);
        }
        File.Move(temporary, _path, overwrite: true);
        _file = SecretFiles.Create(_path, FileMode.Open);
    }

    // Length, number, nonce, tag, encrypted JSON. The number is authenticated, so records cannot be exchanged.
    private void Write(FileStream file, FileEvent e)
    {
        var plain = JsonSerializer.SerializeToUtf8Bytes(e, QueueJson.Default.FileEvent);
        var record = new byte[HeaderSize + plain.Length];
        BinaryPrimitives.WriteInt32LittleEndian(record, plain.Length);
        BinaryPrimitives.WriteInt64LittleEndian(record.AsSpan(4), e.Sequence);
        var nonce = record.AsSpan(12, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        _cipher.Encrypt(nonce, plain, record.AsSpan(HeaderSize), record.AsSpan(12 + NonceSize, TagSize), record.AsSpan(4, 8));
        file.Write(record);
    }

    private void Load()
    {
        var header = new byte[HeaderSize];
        long good = 0;
        while (_file.ReadAtLeast(header, HeaderSize, throwOnEndOfStream: false) == HeaderSize)
        {
            var length = BinaryPrimitives.ReadInt32LittleEndian(header);
            if (length is <= 0 or > MaxRecord) break;
            var data = new byte[length];
            if (_file.ReadAtLeast(data, length, throwOnEndOfStream: false) < length) break;
            var plain = new byte[length];
            try { _cipher.Decrypt(header.AsSpan(12, NonceSize), data, header.AsSpan(12 + NonceSize, TagSize), plain, header.AsSpan(4, 8)); }
            catch (CryptographicException) { break; }
            var e = JsonSerializer.Deserialize(plain, QueueJson.Default.FileEvent)!;
            if (e.Sequence > _confirmed) _waiting.Enqueue(e);
            _last = Math.Max(_last, e.Sequence);
            _stored++;
            good = _file.Position;
        }
        if (good == _file.Length) return;
        // The end is damaged: cut off by a crash, or changed by someone. Compare everything, so that nothing is missing.
        _file.SetLength(good);
        SecretFiles.Write(_overflowPath, []);
    }

    public void Dispose()
    {
        _file.Dispose();
        _cipher.Dispose();
    }
}
