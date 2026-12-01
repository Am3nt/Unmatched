using System.Diagnostics;
using Unmatched.Data;

namespace Unmatched.UI.Ui;

/// <summary>
/// Betölti a hős képét az Unmatched-Character-Object\card_images\{mappa} könyvtárból.
/// Először a futtatott program mappájától felfelé keresi a projekt mappáját (így a csapattársak
/// gépén is működik, bárhol van a repó), ha ott nincs, a fejlesztői gép fix útvonalát próbálja.
/// </summary>
public static class HeroImages
{
    // Tartalék: a fejlesztői gépen lévő mappa.
    private const string FallbackRoot =
        @"C:\Users\User\Documents\GitHub\Szoft_Projekt\Unmatched\Unmatched\Unmatched-Character-Object\card_images";

    // Preferencia-sorrend, ha ugyanazon a néven több kiterjesztés is van (az átlátszó PNG az első).
    private static readonly string[] Extensions = { ".png", ".jpg", ".jpeg", ".bmp", ".gif" };

    /// <summary>A kép másolata (a fájl nem záródik le), vagy null, ha nincs meg. A hívó felel a Dispose-ért.</summary>
    public static Bitmap? Load(HeroOption hero)
    {
        try
        {
            var path = FindFile(hero);
            if (path == null)
            {
                Debug.WriteLine($"[HeroImages] Nem található kép: {hero.ImageFolder}\\{hero.ImageName}.*");
                return null;
            }

            using var stream = File.OpenRead(path);
            using var image = Image.FromStream(stream);
            return new Bitmap(image);   // másolat: az átlátszóság megmarad, a fájl nem marad zárolva
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[HeroImages] Hiba a kép betöltésekor ({hero.Id}): {ex.Message}");
            return null;
        }
    }

    private static string? FindFile(HeroOption hero)
    {
        var folder = FindFolder(hero.ImageFolder);
        if (folder == null) return null;

        return Directory.EnumerateFiles(folder)
            .Where(f => string.Equals(Path.GetFileNameWithoutExtension(f), hero.ImageName, StringComparison.OrdinalIgnoreCase)
                        && Extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
            .OrderBy(f => Array.IndexOf(Extensions, Path.GetExtension(f).ToLowerInvariant()))
            .FirstOrDefault();
    }

    private static string? FindFolder(string imageFolder)
    {
        var relative = Path.Combine("Unmatched-Character-Object", "card_images", imageFolder);

        // bin\Debug\net10.0-windows -> felfelé a projekt mappájáig
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, relative);
            if (Directory.Exists(candidate)) return candidate;
        }

        var fallback = Path.Combine(FallbackRoot, imageFolder);
        return Directory.Exists(fallback) ? fallback : null;
    }
}