using System.Text.Json;
using Unmatched.Core.Board;

namespace Unmatched.Data;

/// <summary>Egy mező helye a pálya képén, a kép saját pixelében (a layout JSON "image_width" x "image_height" méretéhez képest).</summary>
public record SpaceLayout(int Row, int Col, float X, float Y, float Radius);

/// <summary>
/// A pálya: GameBoard (mezők, zónák, szomszédságok) + az, hogy az egyes mezők hol vannak a pálya képén.
/// A Data\Maps\*.layout.json fájlból épül. A mező azonosítója: sor * Cols + oszlop.
///
/// A szomszédságot az "edges" lista adja ([sor, oszlop, sor, oszlop]); a rajzolt vonalak a képen
/// ívesek is lehetnek, ezért a mezők geometriai helyzetéből nem lehet kitalálni őket.
/// </summary>
public class MapLayout
{
    private readonly Dictionary<int, SpaceLayout> _byId = new();
    private readonly Dictionary<int, Space> _starts = new();
    private readonly Dictionary<int, string> _zoneNames = new();

    public string MapId { get; private set; } = "";

    /// <summary>A pálya képe, a projekt mappájához viszonyított útvonallal.</summary>
    public string ImagePath { get; private set; } = "";
    public int ImageWidth { get; private set; }
    public int ImageHeight { get; private set; }
    public int Rows { get; private set; }
    public int Cols { get; private set; }

    public GameBoard Board { get; } = new();

    /// <summary>A képen látható ◆1..◆4 jelölők mezői (melyik játékos/figura hová kerül: szabálykönyv szerint).</summary>
    public IReadOnlyDictionary<int, Space> StartMarkers => _starts;

    /// <summary>Zónaazonosító (kettőhatvány) -> név.</summary>
    public IReadOnlyDictionary<int, string> ZoneNames => _zoneNames;

    public SpaceLayout LayoutOf(Space space) => _byId[space.Id];

    public Space? SpaceAt(int row, int col) => Board.Spaces.FirstOrDefault(s => s.Id == row * Cols + col);

    public static MapLayout LoadFromFile(string path) => Parse(File.ReadAllText(path));

    public static MapLayout Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var map = new MapLayout
        {
            MapId = root.GetProperty("map_id").GetString() ?? "",
            ImagePath = root.GetProperty("image").GetString() ?? "",
            ImageWidth = root.GetProperty("image_width").GetInt32(),
            ImageHeight = root.GetProperty("image_height").GetInt32(),
            Rows = root.GetProperty("rows").GetInt32(),
            Cols = root.GetProperty("cols").GetInt32()
        };

        // 1) mezők: zónák (bitmaszk -> zónaazonosítók) és helyzet a képen
        foreach (var s in root.GetProperty("spaces").EnumerateArray())
        {
            int row = s.GetProperty("row").GetInt32();
            int col = s.GetProperty("col").GetInt32();
            int id = row * map.Cols + col;

            map.Board.AddSpace(id, SplitBits(s.GetProperty("zones").GetInt32()));
            map._byId[id] = new SpaceLayout(row, col,
                s.GetProperty("x").GetSingle(), s.GetProperty("y").GetSingle(), s.GetProperty("r").GetSingle());
        }

        // 2) szomszédságok
        foreach (var e in root.GetProperty("edges").EnumerateArray())
        {
            var v = e.EnumerateArray().Select(x => x.GetInt32()).ToArray();
            if (v.Length != 4)
                throw new InvalidOperationException("Az 'edges' elemei [sor, oszlop, sor, oszlop] alakúak.");

            int a = v[0] * map.Cols + v[1];
            int b = v[2] * map.Cols + v[3];
            if (!map._byId.ContainsKey(a) || !map._byId.ContainsKey(b))
                throw new InvalidOperationException($"Ismeretlen mező az élben: [{string.Join(", ", v)}].");

            map.Board.Connect(a, b);
        }

        // 3) opcionális: kezdőjelölők és zónanevek
        if (root.TryGetProperty("start_markers", out var markers))
        {
            foreach (var p in markers.EnumerateObject())
            {
                var rc = p.Value.EnumerateArray().Select(x => x.GetInt32()).ToArray();
                var space = map.SpaceAt(rc[0], rc[1]);
                if (space != null && int.TryParse(p.Name, out int number)) map._starts[number] = space;
            }
        }

        if (root.TryGetProperty("zone_names", out var names))
        {
            foreach (var p in names.EnumerateObject())
                if (int.TryParse(p.Name, out int zone)) map._zoneNames[zone] = p.Value.GetString() ?? "";
        }

        return map;
    }

    /// <summary>12 -> {4, 8}: a bitmaszk bitjeiből a zónaazonosítók.</summary>
    private static int[] SplitBits(int mask)
    {
        var result = new List<int>();
        for (int bit = 1; bit > 0 && bit <= mask; bit <<= 1)
            if ((mask & bit) != 0) result.Add(bit);
        return result.ToArray();
    }
}
