using System.Globalization;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using AvlInspector.Protocol;

namespace AvlInspector.App.Views;

public partial class MainWindow : Window
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly TrackMap _map = new();
    private DecodedPacket? _packet;
    private FieldItem? _root;
    private string[] _byteHex = [];
    private List<RecordRow> _rows = [];
    private bool _syncingSelection;

    public MainWindow()
        : this(null)
    {
    }

    public MainWindow(string? initialPacket)
    {
        InitializeComponent();
        MapView.Map = _map.Map;

        var samples = new MenuFlyout();
        foreach (var sample in Samples.All)
        {
            var item = new MenuItem { Header = sample.Title };
            item.Click += (_, _) => LoadSample(sample);
            samples.Items.Add(item);
        }

        SamplesButton.Flyout = samples;
        AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel);

        if (!string.IsNullOrWhiteSpace(initialPacket))
        {
            PacketInput.Text = initialPacket;
            Opened += (_, _) => Decode();
        }
    }

    /// <summary>One AVL record as shown in the record list and the records table.</summary>
    public sealed class RecordRow(AvlRecord record, IReadOnlyList<string> cells)
    {
        public AvlRecord Record { get; } = record;

        public int Index => Record.Index;

        public string Time => Record.Timestamp.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", Inv);

        public string Latitude => Record.Gps.Latitude?.ToString("0.0000000", Inv) ?? "—";

        public string Longitude => Record.Gps.Longitude?.ToString("0.0000000", Inv) ?? "—";

        public IReadOnlyList<string> Cells { get; } = cells;
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && (e.KeyModifiers.HasFlag(KeyModifiers.Meta) || e.KeyModifiers.HasFlag(KeyModifiers.Control)))
        {
            Decode();
            e.Handled = true;
        }
    }

    private void LoadSample(Samples.Sample sample)
    {
        PacketInput.Text = sample.Hex;
        TransportBox.SelectedIndex = 0;
        Decode();
    }

    private void OnDecode(object? sender, RoutedEventArgs e) => Decode();

    private void Decode()
    {
        byte[] bytes;
        try
        {
            bytes = HexInput.Parse(PacketInput.Text);
        }
        catch (FormatException ex)
        {
            SetStatus($"Invalid hex: {ex.Message}", "error");
            return;
        }

        if (bytes.Length == 0)
        {
            SetStatus("Nothing to decode: paste a packet first.", "warning");
            return;
        }

        var transport = TransportBox.SelectedIndex switch
        {
            1 => Transport.Tcp,
            2 => Transport.Udp,
            _ => AvlDecoder.GuessTransport(bytes),
        };

        _packet = AvlDecoder.Decode(bytes, transport);
        _root = new FieldItem(_packet.Root, bytes);
        _byteHex = bytes.Select(b => b.ToString("X2", Inv)).ToArray();

        FieldTree.ItemsSource = new[] { _root };
        ShowBytes(null);
        FillRecords(_packet);
        _map.Show(_packet.Records);
        ExpandButton.IsEnabled = CollapseButton.IsEnabled = true;

        UpdateStatus(_packet);
    }

    private void UpdateStatus(DecodedPacket p)
    {
        var parts = new List<string> { p.Transport.ToString().ToUpperInvariant(), $"{p.Bytes.Length} bytes" };
        if (p.CodecId is { } codec)
            parts.Add(codec switch { 0x8E => "Codec 8E", _ => $"Codec {codec}" });
        if (p.Imei is { } imei)
            parts.Add($"IMEI {imei}");
        parts.Add(p.Command is { } c ? $"{c.Kind}: {c.Text}" : $"{p.Records.Count} record(s)");
        if (p.CrcValid is { } crc)
            parts.Add(crc ? "CRC ok" : "CRC mismatch");

        var summary = string.Join("  ·  ", parts);
        if (p.Error is not null)
            SetStatus($"{summary}  ·  Error: {p.Error}", "error");
        else if (p.Warnings.Count > 0)
            SetStatus($"{summary}  ·  {p.Warnings.Count} warning(s): {string.Join("; ", p.Warnings)}", "warning");
        else
            SetStatus(summary, null);
    }

    private void SetStatus(string text, string? cssClass)
    {
        StatusText.Text = text;
        ToolTip.SetTip(StatusText, text);
        StatusText.Classes.Set("error", cssClass == "error");
        StatusText.Classes.Set("warning", cssClass == "warning");
    }

    private void FillRecords(DecodedPacket p)
    {
        var ioIds = p.Records.SelectMany(r => r.IoValues.Select(v => v.Id)).Distinct().Order().ToList();
        var hasGeneration = p.Records.Any(r => r.GenerationType is not null);

        var headers = new List<string> { "#", "Time (UTC)", "Priority", "Latitude", "Longitude", "Altitude", "Angle", "Sats", "Speed", "Event" };
        if (hasGeneration)
            headers.Add("Gen. type");
        headers.AddRange(ioIds.Select(id => $"IO {id}"));

        _rows = p.Records.Select(r =>
        {
            var g = r.Gps;
            var cells = new List<string>
            {
                r.Index.ToString(Inv),
                r.Timestamp.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", Inv),
                r.Priority.ToString(),
                g.Latitude?.ToString("0.0000000", Inv) ?? "",
                g.Longitude?.ToString("0.0000000", Inv) ?? "",
                g.Altitude?.ToString(Inv) ?? "",
                g.Angle?.ToString("0.#", Inv) ?? "",
                g.Satellites?.ToString(Inv) ?? "",
                g.Speed?.ToString(Inv) ?? "",
                r.EventIoId?.ToString(Inv) ?? "",
            };
            if (hasGeneration)
                cells.Add(r.GenerationType?.ToString(Inv) ?? "");
            var byId = r.IoValues.GroupBy(v => v.Id).ToDictionary(gr => gr.Key, gr => string.Join(", ", gr));
            cells.AddRange(ioIds.Select(id => byId.GetValueOrDefault(id, "")));
            return new RecordRow(r, cells);
        }).ToList();

        RecordTable.Columns.Clear();
        for (var i = 0; i < headers.Count; i++)
            RecordTable.Columns.Add(new DataGridTextColumn { Header = headers[i], Binding = new Binding($"Cells[{i}]") });

        RecordTable.ItemsSource = _rows;
        RecordList.ItemsSource = _rows;
    }

    private void OnFieldSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (FieldTree.SelectedItem is not FieldItem item)
            return;

        ShowBytes(item.Node);
        if (item.Record is { } record)
            SelectRecord(record, highlightBytes: false);
    }

    private void OnRecordSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingSelection || (sender as DataGrid)?.SelectedItem is not RecordRow row)
            return;

        SelectRecord(row.Record, highlightBytes: true);
    }

    private void SelectRecord(AvlRecord record, bool highlightBytes)
    {
        _syncingSelection = true;
        try
        {
            var row = _rows.FirstOrDefault(r => r.Record == record);
            RecordList.SelectedItem = row;
            RecordTable.SelectedItem = row;
            if (row is not null)
                RecordList.ScrollIntoView(row, null);
        }
        finally
        {
            _syncingSelection = false;
        }

        _map.Select(record, center: true);

        if (highlightBytes && _packet is not null)
            ShowBytes(_packet.Root.Descendants().FirstOrDefault(n => n.Record == record));
    }

    /// <summary>Shows the packet bytes, highlighting the ones covered by <paramref name="node"/>.</summary>
    private void ShowBytes(FieldNode? node)
    {
        BytesPanel.IsVisible = _byteHex.Length > 0;
        var inlines = new InlineCollection();

        var start = node is { Length: > 0 } ? Math.Clamp(node.Offset, 0, _byteHex.Length) : _byteHex.Length;
        var end = node is { Length: > 0 } ? Math.Clamp(node.Offset + node.Length, start, _byteHex.Length) : _byteHex.Length;

        if (start > 0)
            inlines.Add(new Run(string.Join(' ', _byteHex[..start]) + (end > start ? " " : "")));
        if (end > start)
        {
            inlines.Add(new Run(string.Join(' ', _byteHex[start..end]))
            {
                Background = new SolidColorBrush(Color.FromRgb(0xFA, 0xCC, 0x15)),
                Foreground = Brushes.Black,
                FontWeight = FontWeight.SemiBold,
            });
        }

        if (end < _byteHex.Length)
            inlines.Add(new Run((end > 0 ? " " : "") + string.Join(' ', _byteHex[end..])));

        BytesView.Inlines = inlines;
    }

    private void OnExpandAll(object? sender, RoutedEventArgs e) => _root?.ExpandAll(true);

    private void OnCollapseAll(object? sender, RoutedEventArgs e) => _root?.ExpandAll(false);

    private void OnToggleMap(object? sender, RoutedEventArgs e)
    {
        var show = MapToggle.IsChecked == true;
        MapPanel.IsVisible = show;
        MapSplitter.IsVisible = show;
        Body.ColumnDefinitions[2].Width = show ? new GridLength(440) : new GridLength(0);
    }
}
