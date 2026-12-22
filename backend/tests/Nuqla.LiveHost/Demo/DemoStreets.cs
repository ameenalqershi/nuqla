using System.Collections.Concurrent;

namespace Demo;

internal sealed record DemoRoad(long Meters, long Seconds, IReadOnlyList<(double Lat, double Lng)> Points);

/// <summary>The fastest way along the real streets of the demo cities. It reads the same street files
/// as the apps, which tools/build-street-maps.py makes and describes.</summary>
internal sealed class DemoStreets
{
    private const double Unit = 1.1132; // metres in 1/100000 of a degree
    private static readonly double[] Speeds = [16, 13, 11, 9, 6]; // metres a second, main roads first
    private static readonly Lazy<DemoStreets[]> Cities = new(() => new[] { "sanaa", "aden", "taiz" }.Select(Read).ToArray());
    private static readonly ConcurrentDictionary<((double, double), (double, double)), DemoRoad?> Found = new();

    private readonly Dictionary<(int Lat, int Lng), List<((int Lat, int Lng) To, double Seconds)>> roads = [];
    private int south, west, north, east;
    private double narrow;

    /// <summary>Null when the two places are not in one city of the demo.</summary>
    public static DemoRoad? Route((double Lat, double Lng) from, (double Lat, double Lng) to)
    {
        if (from == to) return null;
        if (Found.Count > 5000) Found.Clear();
        return Found.GetOrAdd((from, to), _ => Cities.Value.FirstOrDefault(c => c.Holds(from) && c.Holds(to))?.Search(from, to));
    }

    /// <summary>Where a car is after this part of its way, from 0 to 1.</summary>
    public static (double Lat, double Lng) Along((double Lat, double Lng) from, (double Lat, double Lng) to, double part)
    {
        if (part >= 1) return to;
        var points = Route(from, to)?.Points ?? [from, to];
        var left = points.Zip(points.Skip(1), DemoWorld.Meters).Sum() * part;
        foreach (var (a, b) in points.Zip(points.Skip(1)))
        {
            var step = DemoWorld.Meters(a, b);
            if (left <= step) return step == 0 ? a : (a.Lat + (b.Lat - a.Lat) * left / step, a.Lng + (b.Lng - a.Lng) * left / step);
            left -= step;
        }
        return to;
    }

    private bool Holds((double Lat, double Lng) p) => p.Lat * 1e5 > south && p.Lat * 1e5 < north && p.Lng * 1e5 > west && p.Lng * 1e5 < east;

    private double Meters((int Lat, int Lng) a, (int Lat, int Lng) b) =>
        Math.Sqrt(Math.Pow(a.Lat - b.Lat, 2) + Math.Pow((a.Lng - b.Lng) * narrow, 2)) * Unit;

    private DemoRoad? Search((double Lat, double Lng) from, (double Lat, double Lng) to)
    {
        (int Lat, int Lng) Point((double Lat, double Lng) p) => ((int)Math.Round(p.Lat * 1e5), (int)Math.Round(p.Lng * 1e5));
        var (start, end) = (Point(from), Point(to));
        var (first, last) = (roads.Keys.MinBy(p => Meters(p, start)), roads.Keys.MinBy(p => Meters(p, end)));
        var best = new Dictionary<(int, int), double> { [first] = 0 };
        var back = new Dictionary<(int Lat, int Lng), (int Lat, int Lng)>();
        var open = new PriorityQueue<(int Lat, int Lng), double>([(first, 0)]);
        var done = new HashSet<(int, int)>();
        while (open.TryDequeue(out var at, out _) && at != last)
        {
            if (!done.Add(at)) continue;
            foreach (var (next, seconds) in roads[at])
            {
                var total = best[at] + seconds;
                if (best.TryGetValue(next, out var known) && known <= total) continue;
                best[next] = total; back[next] = at;
                open.Enqueue(next, total + Meters(next, last) / Speeds[0]);
            }
        }
        if (first != last && !back.ContainsKey(last)) return null;
        var points = new List<(int Lat, int Lng)> { end };
        for (var at = last; ; at = back[at]) { points.Add(at); if (at == first) break; }
        points.Add(start); points.Reverse();
        var meters = Math.Max(1, (long)points.Zip(points.Skip(1), Meters).Sum());
        var walked = (Meters(start, first) + Meters(last, end)) / Speeds[4];
        return new(meters, Math.Max(1, (long)(best[last] + walked)), points.Select(p => (p.Lat / 1e5, p.Lng / 1e5)).ToArray());
    }

    private static DemoStreets Read(string city)
    {
        var root = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(root, "packages", "nuqla_app"))) root = Path.GetDirectoryName(root) ?? throw new DirectoryNotFoundException("packages/nuqla_app");
        var bytes = File.ReadAllBytes(Path.Combine(root, "packages", "nuqla_app", "assets", "maps", city + ".map"));
        int offset = 0, lat = 0, lng = 0;
        int Number()
        {
            for (int value = 0, shift = 0; ; shift += 7)
            {
                var part = bytes[offset++];
                value |= (part & 127) << shift;
                if (part < 128) return value;
            }
        }
        int Signed() { var value = Number(); return value % 2 == 0 ? value / 2 : -(value / 2) - 1; }
        (int Lat, int Lng)[] Points()
        {
            var line = new (int, int)[Number()];
            for (var i = 0; i < line.Length; i++) line[i] = (lat += Signed(), lng += Signed());
            return line;
        }
        if (Number() != 1) throw new InvalidDataException("Unknown street map");
        var map = new DemoStreets { south = Signed(), west = Signed(), north = Signed(), east = Signed() };
        map.narrow = Math.Cos((map.south + map.north) / 2.0 / 1e5 * Math.PI / 180);
        for (var names = Number(); names > 0; names--) { var length = Number(); offset += length; }
        for (var areas = Number(); areas > 0; areas--) { Number(); Points(); }
        for (var count = Number(); count > 0; count--)
        {
            var kind = Number(); Number();
            var line = Points();
            for (var i = 1; i < line.Length; i++)
            {
                var seconds = map.Meters(line[i - 1], line[i]) / Speeds[kind & 7];
                map.Join(line[i - 1], line[i], seconds);
                // The two sides of a wide road lie side by side at this scale. Allowing the other side at a
                // price keeps the demo's line from running past a place and turning back beside itself.
                map.Join(line[i], line[i - 1], (kind & 8) == 0 ? seconds : seconds * 1.4);
            }
        }
        return map;
    }

    private void Join((int, int) from, (int, int) to, double seconds)
    {
        if (!roads.TryGetValue(from, out var ways)) roads[from] = ways = [];
        ways.Add((to, seconds));
        if (!roads.ContainsKey(to)) roads[to] = [];
    }
}
