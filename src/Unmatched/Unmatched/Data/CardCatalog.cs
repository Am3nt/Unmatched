using System.Text.Json;

namespace Unmatched.Data;

/// <summary>
/// Az összes kártya a memóriában. Először a Firestore-ból tölt (friss adat), és eltárolja egy helyi
/// gyorsítótárba (%LOCALAPPDATA%\Unmatched\cards-cache.json). Ha a Firestore nem érhető el, a
/// gyorsítótárból olvas, így a játék hálózati hiba után is indul, ha egyszer már sikerült betölteni.
/// </summary>
public class CardCatalog
{
    private static readonly string CachePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Unmatched", "cards-cache.json");

    private static CardCatalog? _current;

    public IReadOnlyList<CardRecord> Records { get; }

    /// <summary>Honnan származik az adat (megjelenítéshez): "Firestore" vagy a helyi gyorsítótár.</summary>
    public string Source { get; }

    public CardCatalog(IReadOnlyList<CardRecord> records, string source)
    {
        Records = records;
        Source = source;
    }

    /// <summary>Az egyszer betöltött katalógus (a további hívások nem kérdeznek újra a hálózaton).</summary>
    public static async Task<CardCatalog> GetAsync()
    {
        if (_current != null) return _current;

        try
        {
            var records = await FirestoreCardSource.FetchAsync();
            if (records.Count == 0)
                throw new InvalidOperationException(
                    "A Firestore heroes/{hős}/cards gyűjteményei üresek vagy nem léteznek.");

            SaveCache(records);
            _current = new CardCatalog(records, "Firestore");
        }
        catch (Exception ex)
        {
            var cached = LoadCache();
            if (cached == null)
                throw new InvalidOperationException($"A kártyák betöltése nem sikerült: {ex.Message}", ex);

            _current = new CardCatalog(cached, "helyi gyorsítótár (a Firestore nem érhető el)");
        }

        return _current;
    }

    /// <summary>A hős paklija a játékmotor leíróival (egy lap Count darabszámmal szerepel).</summary>
    public IReadOnlyList<CardDef> DeckFor(string heroId) =>
        Records.Where(r => string.Equals(r.HeroId, heroId, StringComparison.OrdinalIgnoreCase))
               // Fix sorrend (a hálózati játékban mindkét gépen ugyanaz a pakli-sorrend kell a keverés előtt).
               .OrderBy(r => r.Title, StringComparer.Ordinal).ThenBy(r => r.Type).ThenBy(r => r.User)
               .Select(r => r.ToCardDef())
               .ToList();

    // ---------- gyorsítótár ----------

    private static void SaveCache(IReadOnlyList<CardRecord> records)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(CachePath)!);
            File.WriteAllText(CachePath, JsonSerializer.Serialize(records));
        }
        catch (Exception)
        {
            // a gyorsítótár csak segítség: ha nem menthető, a játék így is működik
        }
    }

    private static IReadOnlyList<CardRecord>? LoadCache()
    {
        try
        {
            if (!File.Exists(CachePath)) return null;
            var records = JsonSerializer.Deserialize<List<CardRecord>>(File.ReadAllText(CachePath));
            return records is { Count: > 0 } ? records : null;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
