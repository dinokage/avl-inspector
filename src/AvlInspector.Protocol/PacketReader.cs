using System.Buffers.Binary;
using System.Globalization;

namespace AvlInspector.Protocol;

/// <summary>Thrown when a packet is structurally invalid (truncated, unknown codec, ...).</summary>
public sealed class AvlFormatException(string message) : Exception(message);

/// <summary>
/// Big-endian cursor over a packet. Every read is recorded as a <see cref="FieldNode"/>
/// under the currently open group, which is how the annotated tree is built.
/// </summary>
internal sealed class PacketReader
{
    private readonly byte[] _data;
    private readonly Stack<FieldNode> _open = new();

    public PacketReader(byte[] data, FieldNode root)
    {
        _data = data;
        _open.Push(root);
    }

    public int Position { get; private set; }

    public int Remaining => _data.Length - Position;

    public ReadOnlySpan<byte> Data => _data;

    private FieldNode Current => _open.Peek();

    /// <summary>The field most recently added to the current group.</summary>
    public FieldNode LastField => Current.Children.Count > 0 ? Current.Children[^1] : Current;

    /// <summary>Opens a group node; everything read until the scope is disposed becomes its children.</summary>
    public GroupScope Group(string name)
    {
        var node = new FieldNode(name, Position, 0, isGroup: true);
        Current.Add(node);
        _open.Push(node);
        return new GroupScope(this, node);
    }

    private void Close(FieldNode node)
    {
        // Pop up to and including the node (tolerates exceptions unwinding nested scopes).
        while (_open.Count > 1)
        {
            var top = _open.Pop();
            top.Length = Position - top.Offset;
            if (ReferenceEquals(top, node))
                break;
        }
    }

    public readonly struct GroupScope(PacketReader reader, FieldNode node) : IDisposable
    {
        public FieldNode Node => node;

        public void Dispose() => reader.Close(node);
    }

    private ReadOnlySpan<byte> Take(int count, string name)
    {
        if (count < 0 || count > Remaining)
        {
            var message = $"Packet ends early: '{name}' needs {count} byte(s) at offset {Position}, only {Remaining} left.";

            // Leave a marker where decoding stopped so viewers can point at it.
            var marker = Leaf(name, Position, Remaining, "(truncated)");
            marker.Status = FieldStatus.Error;
            marker.Note = message;
            throw new AvlFormatException(message);
        }

        var span = _data.AsSpan(Position, count);
        Position += count;
        return span;
    }

    private FieldNode Leaf(string name, int offset, int length, string display, ulong? raw = null)
    {
        var node = new FieldNode(name, offset, length, isGroup: false) { Display = display, RawValue = raw };
        Current.Add(node);
        return node;
    }

    /// <summary>Reads an unsigned big-endian integer of 1..8 bytes.</summary>
    public ulong ReadUnsigned(string name, int size, Func<ulong, string>? format = null)
    {
        var offset = Position;
        var value = ToUInt64(Take(size, name));
        Leaf(name, offset, size, format?.Invoke(value) ?? value.ToString(CultureInfo.InvariantCulture), value);
        return value;
    }

    /// <summary>Reads a two's-complement big-endian integer of 1..8 bytes.</summary>
    public long ReadSigned(string name, int size, Func<long, string>? format = null)
    {
        var offset = Position;
        var raw = ToUInt64(Take(size, name));
        var shift = 64 - (8 * size);
        var value = (long)(raw << shift) >> shift;
        Leaf(name, offset, size, format?.Invoke(value) ?? value.ToString(CultureInfo.InvariantCulture), raw);
        return value;
    }

    /// <summary>Reads an IEEE-754 big-endian float.</summary>
    public float ReadSingle(string name, Func<float, string>? format = null)
    {
        var offset = Position;
        var value = BinaryPrimitives.ReadSingleBigEndian(Take(4, name));
        Leaf(name, offset, 4, format?.Invoke(value) ?? value.ToString(CultureInfo.InvariantCulture));
        return value;
    }

    public byte[] ReadBytes(string name, int size, Func<byte[], string>? format = null)
    {
        var offset = Position;
        var bytes = Take(size, name).ToArray();
        Leaf(name, offset, size, format?.Invoke(bytes) ?? Convert.ToHexString(bytes));
        return bytes;
    }

    /// <summary>Adds a field describing bytes that were already consumed (e.g. bit fields).</summary>
    public FieldNode Describe(string name, int offset, int length, string display, ulong? raw = null) =>
        Leaf(name, offset, length, display, raw);

    /// <summary>Records a problem on the most recently added field of the current group.</summary>
    public void Flag(FieldStatus status, string note)
    {
        var target = Current.Children.Count > 0 ? Current.Children[^1] : Current;
        target.Status = status;
        target.Note = note;
    }

    public static ulong ToUInt64(ReadOnlySpan<byte> bytes)
    {
        ulong value = 0;
        foreach (var b in bytes)
            value = (value << 8) | b;
        return value;
    }
}
