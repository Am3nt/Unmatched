using System.Globalization;
using System.Text.Json;
using Unmatched.Core.Cards;

namespace Unmatched.Data;

/// <summary>
/// Lekérdezi a kártyákat a Firestore-ból a REST felületen (nincs szükség service account kulcsra, ezért
/// minden csapattárs gépén működik). Ehhez a Firestore szabályainak engedniük kell a kártyák olvasását.
///
/// A kártyák helye: heroes/{hős azonosítója}/cards/{azonosító}, pl. heroes/Arthur/cards/26.
/// A sidekick lapjai is ebben a gyűjteményben vannak (a whos_card = 2 jelzi őket).
/// </summary>
public static class FirestoreCardSource
{
    public const string ProjectId = "szoftfejleszt";

    private const string HeroesCollection = "heroes";
    private const string CardsCollection = "cards";
    private const int PageSize = 300;

    private static readonly HttpClient SharedHttp = new() { Timeout = TimeSpan.FromSeconds(15) };

    /// <param name="heroIds">Mely hősök kártyáit kérje. Alapból a HeroCatalog hősei (a dokumentumazonosítók: Arthur, Medusa).</param>
    public static async Task<IReadOnlyList<CardRecord>> FetchAsync(
        IEnumerable<string>? heroIds = null, HttpClient? http = null, CancellationToken cancellationToken = default)
    {
        var client = http ?? SharedHttp;
        var ids = heroIds ?? HeroCatalog.All.Select(h => h.Id);

        var records = new List<CardRecord>();
        foreach (var heroId in ids)
        {
            var heroCards = await FetchHeroAsync(client, heroId, cancellationToken);
            if (heroCards.Count == 0)
                throw new InvalidOperationException(
                    $"A {HeroesCollection}/{heroId}/{CardsCollection} gyűjtemény üres vagy nem létezik " +
                    "(ellenőrizd a hős dokumentumának azonosítóját a Firestore-ban).");

            records.AddRange(heroCards);
        }
        return records;
    }

    private static async Task<IReadOnlyList<CardRecord>> FetchHeroAsync(HttpClient client, string heroId, CancellationToken ct)
    {
        var records = new List<CardRecord>();
        string? pageToken = null;

        do
        {
            var url = $"https://firestore.googleapis.com/v1/projects/{ProjectId}/databases/(default)/documents/" +
                      $"{HeroesCollection}/{Uri.EscapeDataString(heroId)}/{CardsCollection}?pageSize={PageSize}";
            if (pageToken != null) url += "&pageToken=" + Uri.EscapeDataString(pageToken);

            using var response = await client.GetAsync(url, ct);
            var json = await response.Content.ReadAsStringAsync(ct);

            if (!response.IsSuccessStatusCode)
            {
                string hint = (int)response.StatusCode == 403
                    ? " (a Firestore szabályai nem engedik a kártyák olvasását)"
                    : "";
                throw new InvalidOperationException($"Firestore hiba: {(int)response.StatusCode}{hint} {Shorten(json)}");
            }

            records.AddRange(ParseListResponse(json, heroId, out pageToken));
        }
        while (pageToken != null);

        return records;
    }

    /// <summary>
    /// Egy gyűjtemény listázásának válaszából kártyák. A válasz { documents: [ { name, fields } ... ], nextPageToken }
    /// alakú; üres gyűjteménynél a "documents" mező hiányzik.
    /// </summary>
    public static IReadOnlyList<CardRecord> ParseListResponse(string json, string heroId, out string? nextPageToken)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        nextPageToken = root.TryGetProperty("nextPageToken", out var token) ? token.GetString() : null;

        var records = new List<CardRecord>();
        if (root.TryGetProperty("documents", out var documents))
        {
            foreach (var document in documents.EnumerateArray())
                if (document.TryGetProperty("fields", out var fields))
                    records.Add(ToRecord(fields, heroId));
        }
        return records;
    }

    // ---------- mezők olvasása ----------

    private static CardRecord ToRecord(JsonElement fields, string pathHeroId)
    {
        string title = GetString(fields, "title");
        string heroId = GetString(fields, "hero_id");

        return new CardRecord(
            HeroId: heroId.Length > 0 ? heroId : pathHeroId,   // ha a mező hiányzik, a dokumentum helye dönt
            Title: title,
            Type: ParseType(GetString(fields, "type"), title),
            CombatValue: GetInt(fields, "combat_value", 0),
            BoostValue: GetInt(fields, "boost_value", 0),
            DeckQuantity: GetInt(fields, "deck_quantity", 1),
            EffectText: GetString(fields, "effect_text"),
            User: ParseUser(GetInt(fields, "whos_card", 0), title));
    }

    private static CardType ParseType(string type, string title) => type.Trim().ToLowerInvariant() switch
    {
        "attack" => CardType.Attack,
        "defense" or "defence" => CardType.Defense,
        "versatile" => CardType.Versatile,
        "scheme" => CardType.Scheme,
        _ => throw new InvalidOperationException($"Ismeretlen kártyatípus: '{type}' (lap: {title}).")
    };

    private static CardUser ParseUser(int whosCard, string title) => whosCard switch
    {
        0 => CardUser.Both,
        1 => CardUser.Hero,
        2 => CardUser.Sidekick,
        _ => throw new InvalidOperationException($"Ismeretlen whos_card érték: {whosCard} (lap: {title}).")
    };

    internal static string GetString(JsonElement fields, string name)
    {
        if (!fields.TryGetProperty(name, out var field)) return "";
        return field.TryGetProperty("stringValue", out var s) ? s.GetString() ?? "" : "";
    }

    /// <summary>Egész szám: integerValue (a Firestore REST szövegként adja), doubleValue vagy számot tartalmazó szöveg.</summary>
    internal static int GetInt(JsonElement fields, string name, int fallback)
    {
        if (!fields.TryGetProperty(name, out var field)) return fallback;

        if (field.TryGetProperty("integerValue", out var i))
            return i.ValueKind == JsonValueKind.String
                ? int.Parse(i.GetString()!, CultureInfo.InvariantCulture)
                : i.GetInt32();

        if (field.TryGetProperty("doubleValue", out var d))
            return (int)Math.Round(d.GetDouble());

        if (field.TryGetProperty("stringValue", out var s) &&
            int.TryParse(s.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
            return parsed;

        return fallback;
    }

    internal static string Shorten(string text) => text.Length <= 300 ? text : text[..300] + "…";
}
