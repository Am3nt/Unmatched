using System.Text.Json;

namespace Unmatched.Data;

/// <summary>A sidekick(ek) adatai. Több azonos figura esetén a Quantity a darabszám (pl. Medusa hárpiái).</summary>
public record SidekickRecord(string Name, int Health, int MoveValue, bool IsRanged, int Quantity);

/// <summary>A hős adatai a heroes/{hős} dokumentumból, a sidekickje a heroes/{hős}/sidekicks gyűjteményből.</summary>
public record HeroRecord(string HeroId, int Health, int MoveValue, bool IsRanged, string EffectText, SidekickRecord Sidekick);

/// <summary>
/// Lekérdezi egy hős és a sidekickjének adatait a Firestore-ból (REST, kulcs nélkül, mint a kártyák).
///
/// A Firestore szerkezete (ellenőrizve a heroes/Arthur és a heroes/Arthur/sidekicks/Merlin dokumentumon):
///   heroes/{hős}                  health, move_value, attack_type, effect_text, hero_id, set_id
///   heroes/{hős}/sidekicks/{név}  health, move_value, attack_type, quantity, sidekick_id, hero_id, set_id
///   attack_type: 0 = közelharci, 1 = távolsági (Arthur 0, Merlin 1).
/// </summary>
public static class FirestoreHeroSource
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    private static string DocumentsRoot =>
        $"https://firestore.googleapis.com/v1/projects/{FirestoreCardSource.ProjectId}/databases/(default)/documents";

    public static async Task<HeroRecord> FetchAsync(string heroId, CancellationToken cancellationToken = default)
    {
        string escaped = Uri.EscapeDataString(heroId);
        string heroPath = $"heroes/{heroId}";

        // 1) a hős dokumentuma
        using var heroDoc = JsonDocument.Parse(await GetAsync($"{DocumentsRoot}/heroes/{escaped}", cancellationToken));
        if (!heroDoc.RootElement.TryGetProperty("fields", out var heroFields))
            throw new InvalidOperationException($"A {heroPath} dokumentum nem található vagy üres.");

        int health = RequireInt(heroFields, "health", heroPath);
        int move = RequireInt(heroFields, "move_value", heroPath);
        bool heroRanged = FirestoreCardSource.GetInt(heroFields, "attack_type", 0) == 1;
        string effectText = FirestoreCardSource.GetString(heroFields, "effect_text");

        // 2) a sidekick(ek)
        using var sidekickDocs = JsonDocument.Parse(
            await GetAsync($"{DocumentsRoot}/heroes/{escaped}/sidekicks?pageSize=100", cancellationToken));

        var sidekicks = new List<SidekickRecord>();
        if (sidekickDocs.RootElement.TryGetProperty("documents", out var documents))
        {
            foreach (var document in documents.EnumerateArray())
                sidekicks.Add(ParseSidekick(document, heroId));
        }
        if (sidekicks.Count == 0)
            throw new InvalidOperationException($"A {heroPath}/sidekicks gyűjtemény üres vagy nem létezik.");

        return new HeroRecord(heroId, health, move, heroRanged, effectText, MergeSidekicks(heroId, sidekicks));
    }

    // ---------- sidekick ----------

    private static SidekickRecord ParseSidekick(JsonElement document, string heroId)
    {
        string path = document.TryGetProperty("name", out var n)
            ? LastSegments(n.GetString() ?? "")
            : $"heroes/{heroId}/sidekicks/?";

        if (!document.TryGetProperty("fields", out var fields))
            throw new InvalidOperationException($"A {path} dokumentum üres.");

        string name = FirestoreCardSource.GetString(fields, "sidekick_id");
        if (name.Length == 0)   // ha a mező hiányzik, a dokumentum neve (az utolsó útvonalrész) a név
            name = path[(path.LastIndexOf('/') + 1)..];

        return new SidekickRecord(
            Name: name,
            Health: RequireInt(fields, "health", path),
            MoveValue: RequireInt(fields, "move_value", path),
            IsRanged: FirestoreCardSource.GetInt(fields, "attack_type", 0) == 1,
            Quantity: Math.Max(1, FirestoreCardSource.GetInt(fields, "quantity", 1)));
    }

    /// <summary>
    /// A motor egy hőshöz egyféle sidekickcsoportot ismer (a SidekickDef darabszámmal). Ha a gyűjteményben több dokumentum
    /// van, azonos adatokkal, darabszámuk összeadódik; különböző adatú sidekickeket egyelőre nem támogatunk.
    /// </summary>
    private static SidekickRecord MergeSidekicks(string heroId, List<SidekickRecord> sidekicks)
    {
        var first = sidekicks[0];
        bool same = sidekicks.All(s => s.Health == first.Health && s.MoveValue == first.MoveValue && s.IsRanged == first.IsRanged);
        if (!same)
            throw new NotSupportedException(
                $"A(z) {heroId} hősnek különböző adatú sidekickjei vannak; a motor egyelőre egyféle sidekickcsoportot kezel.");

        return first with { Quantity = sidekicks.Sum(s => s.Quantity) };
    }

    // ---------- segédek ----------

    /// <summary>Kötelező egész mező: ha hiányzik, a hibaüzenet kiírja a dokumentum mezőit.</summary>
    private static int RequireInt(JsonElement fields, string name, string path)
    {
        if (!fields.TryGetProperty(name, out _))
        {
            var names = string.Join(", ", fields.EnumerateObject().Select(p => p.Name));
            throw new InvalidOperationException($"A(z) {path} dokumentumban nem található a(z) {name} mező. A dokumentum mezői: {names}.");
        }
        return FirestoreCardSource.GetInt(fields, name, 0);
    }

    private static string LastSegments(string documentName)
    {
        int index = documentName.IndexOf("/documents/", StringComparison.Ordinal);
        return index >= 0 ? documentName[(index + "/documents/".Length)..] : documentName;
    }

    private static async Task<string> GetAsync(string url, CancellationToken cancellationToken)
    {
        using var response = await Http.GetAsync(url, cancellationToken);
        var json = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            string hint = (int)response.StatusCode == 403
                ? " (a Firestore szabályai nem engedik a hős és a sidekick adatainak olvasását)"
                : "";
            throw new InvalidOperationException($"Firestore hiba: {(int)response.StatusCode}{hint} {FirestoreCardSource.Shorten(json)}");
        }
        return json;
    }
}
