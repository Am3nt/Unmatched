namespace Unmatched.UI.Ui;

/// <summary>
/// Megkeresi a projekt mappáján belüli fájlokat (pl. a képeket) futás közben.
/// Először a futtatott program mappájától felfelé keresi (bin\Debug\net10.0-windows -> a projekt mappája),
/// így a csapattársak gépén is működik, bárhol van a repó. Ha ott nincs, a fejlesztői gép fix útvonalát próbálja.
/// </summary>
public static class ProjectFiles
{
    // Tartalék: a projekt mappája a fejlesztői gépen.
    private const string FallbackProjectRoot =
        @"C:\Users\User\Documents\GitHub\Szoft_Projekt\Unmatched\Unmatched";

    /// <summary>A fájl teljes útvonala, vagy null, ha nem található.</summary>
    /// <param name="relativePath">A projekt mappájához viszonyított útvonal.</param>
    public static string? Find(string relativePath)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, relativePath);
            if (File.Exists(candidate)) return candidate;
        }

        var fallback = Path.Combine(FallbackProjectRoot, relativePath);
        return File.Exists(fallback) ? fallback : null;
    }

    /// <summary>A mappa teljes útvonala, vagy null, ha nem található (ugyanúgy keres, mint a Find).</summary>
    /// <param name="relativePath">A projekt mappájához viszonyított útvonal.</param>
    public static string? FindDirectory(string relativePath)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, relativePath);
            if (Directory.Exists(candidate)) return candidate;
        }

        var fallback = Path.Combine(FallbackProjectRoot, relativePath);
        return Directory.Exists(fallback) ? fallback : null;
    }
}
