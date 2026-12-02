using System.ComponentModel;
using System.Runtime.CompilerServices;
using AvlInspector.Protocol;

namespace AvlInspector.App;

/// <summary>Tree-view wrapper around a <see cref="FieldNode"/>.</summary>
public sealed class FieldItem : INotifyPropertyChanged
{
    private bool _isExpanded;

    public FieldItem(FieldNode node, byte[] packet, FieldItem? parent = null)
    {
        Node = node;
        Parent = parent;
        Hex = node.IsGroup ? string.Empty : FormatHex(node.HexOf(packet));
        Children = node.Children.Select(c => new FieldItem(c, packet, this)).ToList();
        // Start expanded at the root and along any path that leads to a warning or error.
        _isExpanded = parent is null || node.Descendants().Skip(1).Any(d => d.Status != FieldStatus.Ok);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public FieldNode Node { get; }

    public FieldItem? Parent { get; }

    public IReadOnlyList<FieldItem> Children { get; }

    public string Name => Node.Name;

    public string Value => Node.Display;

    public string Range => Node.Length > 0 ? $"{Node.Offset}+{Node.Length}" : string.Empty;

    public string Hex { get; }

    public string? Note => Node.Note;

    public bool IsWarning => Node.Status == FieldStatus.Warning;

    public bool IsError => Node.Status == FieldStatus.Error;

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded == value) return;
            _isExpanded = value;
            OnPropertyChanged();
        }
    }

    /// <summary>The AVL record this item belongs to, if any.</summary>
    public AvlRecord? Record => Node.Record ?? Parent?.Record;

    public void ExpandAll(bool expanded)
    {
        IsExpanded = expanded || Parent is null;
        foreach (var child in Children)
            child.ExpandAll(expanded);
    }

    private static string FormatHex(string hex) =>
        hex.Length <= 2 ? hex : string.Join(' ', Enumerable.Range(0, hex.Length / 2).Select(i => hex.Substring(i * 2, 2)));

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
