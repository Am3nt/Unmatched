using System.Diagnostics;
using System.Globalization;
using System.Text;
using Unmatched.Core.Fighters;
using Unmatched.Data;

namespace Unmatched.UI.Ui;

/// <summary>
/// Betölti a hősök és segédek képét az Unmatched-Character-Object\card_images könyvtárból.
/// A meglévő HeroOption-alapú betöltés mellett harcos név (Fighter) alapján is megkeresi a portrékat.
/// </summary>
public static class HeroImages
{
    private static readonly string CardImagesRelative =
        Path.Combine("Unmatched-Character-Object", "card_images");

    // Preferencia-sorrend, ha ugyanazon a néven több kiterjesztés is van (az átlátszó PNG az első).
    private static readonly string[] Extensions = { ".png", ".jpg", ".jpeg", ".bmp", ".gif" };

    // Harcosnevek (kisbetűs, ékezet és sorszám nélkül) -> (almappa, fájlnév kiterjesztés nélkül)
    private static readonly Dictionary<string, (string Folder, string FileName)> FighterAliases =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["arthur"] = ("king_arthur", "Arthur"),
            ["king arthur"] = ("king_arthur", "Arthur"),
            ["artur"] = ("king_arthur", "Arthur"),
            ["artur kiraly"] = ("king_arthur", "Arthur"),
            ["merlin"] = ("king_arthur", "Merlin"),
            ["medusa"] = ("medusa", "Meduza"),
            ["meduza"] = ("medusa", "Meduza"),
            ["harpy"] = ("medusa", "Harpie"),
            ["harpie"] = ("medusa", "Harpie"),
            ["harpia"] = ("medusa", "Harpie"),
            ["harpies"] = ("medusa", "Harpie")
        };

    /// <summary>A hős képének másolata (a fájl nem záródik le), vagy null, ha nincs meg. A hívó felel a Dispose-ért.</summary>
    public static Bitmap? Load(HeroOption hero)
    {
        var folder = FindFolder(hero.ImageFolder);
        var path = folder != null ? FindFileInFolder(folder, hero.ImageName) : null;
        if (path == null)
        {
            Debug.WriteLine($"[HeroImages] Nem található kép: {hero.ImageFolder}\\{hero.ImageName}.*");
            return null;
        }

        return LoadBitmap(path, hero.Id);
    }

    /// <summary>Betölti egy pályán lévő harcos (hős vagy segéd) portréját. A hívó felel a Dispose-ért.</summary>
    public static Bitmap? LoadForFighter(Fighter fighter) => LoadForFighter(fighter.Name);

    /// <summary>Betölti egy harcos (hős vagy segéd) portréját név alapján. A hívó felel a Dispose-ért.</summary>
    public static Bitmap? LoadForFighter(string fighterName)
    {
        if (string.IsNullOrWhiteSpace(fighterName)) return null;

        var path = FindFighterFile(fighterName);
        if (path == null)
        {
            Debug.WriteLine($"[HeroImages] Nem található harcos portré: {fighterName}");
            return null;
        }

        return LoadBitmap(path, fighterName);
    }

    private static Bitmap? LoadBitmap(string path, string key)
    {
        try
        {
            using var stream = File.OpenRead(path);
            using var image = Image.FromStream(stream);
            return new Bitmap(image);   // másolat: az átlátszóság megmarad, a fájl nem marad zárolva
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[HeroImages] Hiba a kép betöltésekor ({key} -> {path}): {ex.Message}");
            return null;
        }
    }

    private static string? FindFighterFile(string fighterName)
    {
        string normalized = NormalizeName(fighterName);
        string baseName = StripTrailingNumbers(normalized);

        // 1. Explicit alias-tábla (pl. Medusa -> Meduza.png, Harpy 1 -> Harpie.png)
        if (FighterAliases.TryGetValue(normalized, out var mapped) ||
            FighterAliases.TryGetValue(baseName, out mapped))
        {
            var folder = FindFolder(mapped.Folder);
            if (folder != null)
            {
                var file = FindFileInFolder(folder, mapped.FileName);
                if (file != null) return file;
            }
        }

        // 2. Automatikus keresés a card_images almappáiban (jövőbeli hősökhöz/segédekhez)
        var root = ProjectFiles.FindDirectory(CardImagesRelative);
        if (root == null) return null;

        var nameWords = baseName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string? partialMatch = null;

        foreach (var dir in Directory.EnumerateDirectories(root))
        {
            if (string.Equals(Path.GetFileName(dir), "Maps", StringComparison.OrdinalIgnoreCase))
                continue;

            var candidates = Directory.EnumerateFiles(dir)
                .Where(f => Extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
                .OrderBy(f => Array.IndexOf(Extensions, Path.GetExtension(f).ToLowerInvariant()));

            foreach (var file in candidates)
            {
                string rawName = Path.GetFileNameWithoutExtension(file);
                // A kártyaképekben mindig van aláhúzás (pl. arthur_excalibur, any_feint), azokat kihagyjuk
                if (rawName.Contains('_')) continue;

                string fileNorm = NormalizeName(rawName);
                if (fileNorm == normalized || fileNorm == baseName)
                    return file;

                if (partialMatch == null && nameWords.Contains(fileNorm))
                    partialMatch = file;
            }
        }

        return partialMatch;
    }

    private static string? FindFileInFolder(string folder, string imageName)
    {
        return Directory.EnumerateFiles(folder)
            .Where(f => string.Equals(Path.GetFileNameWithoutExtension(f), imageName, StringComparison.OrdinalIgnoreCase)
                        && Extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
            .OrderBy(f => Array.IndexOf(Extensions, Path.GetExtension(f).ToLowerInvariant()))
            .FirstOrDefault();
    }

    private static string? FindFolder(string imageFolder) =>
        ProjectFiles.FindDirectory(Path.Combine(CardImagesRelative, imageFolder));

    private static string NormalizeName(string input)
    {
        var decomposed = input.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        bool prevSpace = false;

        foreach (char c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                continue;

            if (char.IsLetterOrDigit(c))
            {
                sb.Append(char.ToLowerInvariant(c));
                prevSpace = false;
            }
            else if (!prevSpace && sb.Length > 0)
            {
                sb.Append(' ');
                prevSpace = true;
            }
        }

        return sb.ToString().Trim();
    }

    private static string StripTrailingNumbers(string normalized) =>
        normalized.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9', ' ');
}