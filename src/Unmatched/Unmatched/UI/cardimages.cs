using System.Diagnostics;
using Unmatched.Core.Cards;
using Unmatched.Data;

namespace Unmatched.UI.Ui;

/// <summary>
/// Megkeresi egy kártya képét az Unmatched-Character-Object\card_images\{mappa} könyvtárban.
///
/// A fájlnevek alakja: {előtag}_{címCamelCase}.png, pl. arthur_excalibur.png, merlin_prophecy.png, any_feint.png.
/// A kártya címéből (pl. "THE HOLY GRAIL") csak a betűk/számok számítanak, kisbetűsítve ("theholygrail"),
/// ezt keressük a fájlnév előtag utáni részében. Az előtag (any / hős / sidekick) csak akkor számít,
/// ha ugyanaz a cím többször is szerepel egy mappában.
///
/// A betöltött képek közösek és a program futása alatt megmaradnak: ne szabadítsd fel őket (Dispose).
/// </summary>
public static class CardImages
{
    private static readonly string[] Extensions = { ".png", ".jpg", ".jpeg", ".bmp", ".gif" };

    // képmappa -> normalizált cím -> (előtag, fájl)
    private static readonly Dictionary<string, Dictionary<string, List<(string Prefix, string FilePath)>>> Index = new();
    private static readonly Dictionary<string, Bitmap?> Cache = new();

    /// <summary>A kártya képe, vagy null, ha nem található.</summary>
    public static Bitmap? Load(Card card)
    {
        var path = FindFile(card);
        if (path == null) return null;
        if (Cache.TryGetValue(path, out var cached)) return cached;

        Bitmap? bitmap = null;
        try
        {
            using var stream = File.OpenRead(path);
            using var image = Image.FromStream(stream);
            bitmap = new Bitmap(image);   // másolat: az átlátszóság megmarad, a fájl nem záródik le
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[CardImages] Hiba a kép betöltésekor ({path}): {ex.Message}");
        }

        Cache[path] = bitmap;
        return bitmap;
    }

    private static string? FindFile(Card card)
    {
        var hero = HeroCatalog.All.FirstOrDefault(h =>
            string.Equals(h.Id, card.HeroId, StringComparison.OrdinalIgnoreCase));
        if (hero == null)
        {
            Debug.WriteLine($"[CardImages] Ismeretlen hős a kártyán: '{card.HeroId}' ({card.Name})");
            return null;
        }

        var index = GetIndex(hero.ImageFolder);
        string key = Normalize(card.Name);
        if (!index.TryGetValue(key, out var candidates))
        {
            // Egy-két betűs elírás (pl. a "divineInvention" képfájl a "DIVINE INTERVENTION" lapnál) még elfogadható.
            var closest = index.Keys.Select(k => (Key: k, Distance: EditDistance(k, key))).OrderBy(x => x.Distance).FirstOrDefault();
            if (closest.Key == null || closest.Distance > 2)
            {
                Debug.WriteLine($"[CardImages] Nem található kép: {hero.ImageFolder}\\*_{card.Name}");
                return null;
            }
            candidates = index[closest.Key];
        }
        if (candidates.Count == 1) return candidates[0].FilePath;

        // Ugyanaz a cím többször szerepel: az előtag dönt (any = bárki, hős neve = hős, egyéb = sidekick).
        string heroPrefix = Normalize(hero.Id);
        var preferred = candidates.FirstOrDefault(c => card.User switch
        {
            CardUser.Both => c.Prefix == "any",
            CardUser.Hero => c.Prefix == heroPrefix,
            _ => c.Prefix != "any" && c.Prefix != heroPrefix
        });
        return preferred.FilePath ?? candidates[0].FilePath;
    }

    private static Dictionary<string, List<(string Prefix, string FilePath)>> GetIndex(string imageFolder)
    {
        if (Index.TryGetValue(imageFolder, out var existing)) return existing;

        var index = new Dictionary<string, List<(string Prefix, string FilePath)>>();
        var dir = ProjectFiles.FindDirectory(Path.Combine("Unmatched-Character-Object", "card_images", imageFolder));

        if (dir != null)
        {
            foreach (var file in Directory.EnumerateFiles(dir))
            {
                if (!Extensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase)) continue;

                var name = Path.GetFileNameWithoutExtension(file);
                int underscore = name.IndexOf('_');
                if (underscore <= 0) continue;   // hős- és sidekick-portré (pl. Arthur.png), nem kártya

                var key = Normalize(name[(underscore + 1)..]);
                var prefix = Normalize(name[..underscore]);
                if (!index.TryGetValue(key, out var list)) index[key] = list = new();
                list.Add((prefix, file));
            }
        }
        else
        {
            Debug.WriteLine($"[CardImages] Nem található a képmappa: {imageFolder}");
        }

        Index[imageFolder] = index;
        return index;
    }

    /// <summary>Levenshtein-távolság: hány betű beszúrásával, törlésével vagy cseréjével lesz az egyikből a másik.</summary>
    private static int EditDistance(string a, string b)
    {
        var previous = Enumerable.Range(0, b.Length + 1).ToArray();
        for (int i = 1; i <= a.Length; i++)
        {
            var current = new int[b.Length + 1];
            current[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + cost);
            }
            previous = current;
        }
        return previous[b.Length];
    }

    private static string Normalize(string text) =>
        new(text.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
}
