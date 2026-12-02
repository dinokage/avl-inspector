using AvlInspector.Protocol;
using Mapsui;
using Mapsui.Extensions;
using Mapsui.Layers;
using Mapsui.Nts;
using Mapsui.Projections;
using Mapsui.Styles;
using Mapsui.Tiling;
using NetTopologySuite.Geometries;
using Color = Mapsui.Styles.Color;

namespace AvlInspector.App;

/// <summary>OpenStreetMap view showing the records of a packet as a track.</summary>
internal sealed class TrackMap
{
    private const string UserAgent = "AVL-Inspector (+https://github.com/dinokage/avl-inspector)";

    private static readonly IStyle PointStyle = new SymbolStyle
    {
        SymbolScale = 0.45,
        Fill = new Brush(new Color(220, 38, 38)),
        Outline = new Pen(Color.White, 2),
    };

    private static readonly IStyle SelectedStyle = new SymbolStyle
    {
        SymbolScale = 0.7,
        Fill = new Brush(new Color(22, 163, 74)),
        Outline = new Pen(Color.White, 2.5),
    };

    private readonly MemoryLayer _line = new() { Name = "Track", Style = null };
    private readonly MemoryLayer _points = new() { Name = "Records", Style = null };
    private readonly Dictionary<AvlRecord, PointFeature> _features = [];
    private PointFeature? _selected;

    public TrackMap()
    {
        Map.Layers.Add(OpenStreetMap.CreateTileLayer(UserAgent));
        Map.Layers.Add(_line);
        Map.Layers.Add(_points);
    }

    public Map Map { get; } = new();

    public void Show(IEnumerable<AvlRecord> records)
    {
        _features.Clear();
        _selected = null;

        var positioned = records.Where(r => r.Gps.HasPosition).ToList();
        foreach (var record in positioned)
        {
            var feature = new PointFeature(Project(record));
            feature.Styles.Add(PointStyle);
            _features[record] = feature;
        }

        _points.Features = _features.Values.ToList<IFeature>();
        _line.Features = positioned.Count < 2
            ? []
            : [new GeometryFeature(new LineString(positioned.Select(r => Project(r)).Select(p => new Coordinate(p.X, p.Y)).ToArray()))
            {
                Styles = { new VectorStyle { Line = new Pen(new Color(220, 38, 38, 200), 3) } },
            }];

        Refresh();

        if (positioned.Count == 0)
            return;

        var extent = _points.Extent!;
        if (extent.Width < 300 && extent.Height < 300)
            Map.Navigator.CenterOnAndZoomTo(extent.Centroid, Map.Navigator.Resolutions[Math.Min(17, Map.Navigator.Resolutions.Count - 1)]);
        else
            Map.Navigator.ZoomToBox(extent.Grow(Math.Max(extent.Width, extent.Height) * 0.2));
    }

    public void Select(AvlRecord? record, bool center)
    {
        if (_selected is not null)
        {
            _selected.Styles.Clear();
            _selected.Styles.Add(PointStyle);
            _selected = null;
        }

        if (record is null || !_features.TryGetValue(record, out var feature))
        {
            Refresh();
            return;
        }

        feature.Styles.Clear();
        feature.Styles.Add(SelectedStyle);
        _selected = feature;
        Refresh();

        if (center)
            Map.Navigator.CenterOn(feature.Point);
    }

    private void Refresh()
    {
        _points.DataHasChanged();
        _line.DataHasChanged();
        Map.Refresh();
    }

    private static MPoint Project(AvlRecord r) =>
        SphericalMercator.FromLonLat(r.Gps.Longitude!.Value, r.Gps.Latitude!.Value).ToMPoint();
}
