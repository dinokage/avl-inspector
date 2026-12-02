namespace AvlInspector.Protocol;

/// <summary>Severity attached to a decoded field.</summary>
public enum FieldStatus
{
    Ok,
    Warning,
    Error,
}

/// <summary>
/// One annotated region of a packet: either a leaf value (e.g. "Latitude") or a group of
/// child fields (e.g. "GPS element"). Every node knows the exact byte range it covers,
/// so a UI can highlight it in the raw packet.
/// </summary>
public sealed class FieldNode
{
    private readonly List<FieldNode> _children = [];

    internal FieldNode(string name, int offset, int length, bool isGroup)
    {
        Name = name;
        Offset = offset;
        Length = length;
        IsGroup = isGroup;
    }

    /// <summary>Human readable field name.</summary>
    public string Name { get; internal set; }

    /// <summary>Byte offset of the field from the start of the packet.</summary>
    public int Offset { get; internal set; }

    /// <summary>Number of bytes the field (or group) covers.</summary>
    public int Length { get; internal set; }

    /// <summary>True for container nodes such as "AVL record 1" or "GPS element".</summary>
    public bool IsGroup { get; }

    /// <summary>Decoded value, formatted for display (units included where useful).</summary>
    public string Display { get; internal set; } = string.Empty;

    /// <summary>Raw numeric value when the field is an integer.</summary>
    public ulong? RawValue { get; internal set; }

    /// <summary>Extra information, e.g. why a value is flagged.</summary>
    public string? Note { get; internal set; }

    public FieldStatus Status { get; internal set; } = FieldStatus.Ok;

    /// <summary>The decoded record when this node is an AVL record group; otherwise null.</summary>
    public AvlRecord? Record { get; internal set; }

    public IReadOnlyList<FieldNode> Children => _children;

    internal void Add(FieldNode child) => _children.Add(child);

    /// <summary>Hex of the bytes this node covers, e.g. "0F-14-F6-50".</summary>
    public string HexOf(ReadOnlySpan<byte> packet)
    {
        if (Length <= 0 || Offset < 0 || Offset + Length > packet.Length)
            return string.Empty;
        return Convert.ToHexString(packet.Slice(Offset, Length));
    }

    /// <summary>Depth-first enumeration of this node and all descendants.</summary>
    public IEnumerable<FieldNode> Descendants()
    {
        yield return this;
        foreach (var child in _children)
            foreach (var node in child.Descendants())
                yield return node;
    }

    public override string ToString() => $"{Name} = {Display} [{Offset}+{Length}]";
}
