using System.Globalization;
using System.Text;
using System.Text.Json;
using Unmatched.Core.Cards;
using Unmatched.Data;

namespace Unmatched.UI.Data;

/// <summary>
/// Lekérdezi a kártyákat a Firestore-ból a REST felületen (nincs szükség service account kulcsra, ezért
/// minden csapattárs gépén működik). Ehhez a Firestore szabályainak engedniük kell a kártyák olvasását.
///
/// Gyűjteménycsoport-lekérdezést használ: megtalálja a CollectionId nevű gyűjteményt, akár a gyökérben van,
/// akár egy hős dokumentuma alatt (pl. heroes/Arthur/cards).
/// </summary>
public static class FirestoreCardSource
{
    public const string ProjectId = "szoftfejleszt";

    /// <summary>FELTÉTELEZÉS: a kártyákat tartalmazó gyűjtemény neve. Ha az adatbázisban más, itt írd át.</summary>
    public const string CollectionId = "cards";

    private static readonly HttpClient SharedHttp = new() { Timeout = TimeSpan.FromSeconds(15) };

    public static async Task<IReadOnlyList<CardRecord>> FetchAsync(HttpClient? http = null, CancellationToken cancellationToken = default)
    {
        var client = http ?? SharedHttp;
        var url = $"https://firestore.googleapis.com/v1/projects/{ProjectId}/databases/(default)/documents:runQuery";
        var body = "{\"structuredQuery\":{\"from\":[{\"collectionId\":\"" + CollectionId + "\",\"allDescendants\":true}]}}";

        using var content = new StringContent(body, Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(url, content, cancellationToken);
        var json = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            string hint = (int)response.StatusCode == 403
                ? " (a Firestore szabályai nem engedik a kártyák olvasását)"
                : "";
            throw new InvalidOperationException($"Firestore hiba: {(int)response.StatusCode}{hint} {Shorten(json)}");
        }

        return ParseQueryResponse(json);
    }

    /// <summary>A runQuery válaszából kártyák. A válasz egy lista, elemei { document: {...}, readTime: ... }.</summary>
    public static IReadOnlyList<CardRecord> ParseQueryResponse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
            throw new InvalidOperationException($"Váratlan Firestore válasz: {Shorten(json)}");

        var records = new List<CardRecord>();
        foreach (var item in doc.RootElement.EnumerateArray())
        {
            // üres találatnál az elemben csak a readTime van
            if (!item.TryGetProperty("document", out var document)) continue;
            if (!document.TryGetProperty("fields", out var fields)) continue;

            records.Add(ToRecord(fields));
        }
        return records;
    }

    // ---------- mezők olvasása ----------

    private static CardRecord ToRecord(JsonElement fields)
    {
        string title = GetString(fields, "title");

        return new CardRecord(
            HeroId: GetString(fields, "hero_id"),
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

    private static string GetString(JsonElement fields, string name)
    {
        if (!fields.TryGetProperty(name, out var field)) return "";
        return field.TryGetProperty("stringValue", out var s) ? s.GetString() ?? "" : "";
    }

    /// <summary>Egész szám: integerValue (a Firestore REST szövegként adja), doubleValue vagy számot tartalmazó szöveg.</summary>
    private static int GetInt(JsonElement fields, string name, int fallback)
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

    private static string Shorten(string text) => text.Length <= 300 ? text : text[..300] + "…";
}