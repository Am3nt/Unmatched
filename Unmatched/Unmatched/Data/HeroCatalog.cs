namespace Unmatched.Data;

/// <summary>Egy választható hős. Az Id kerül a szobába (users/{userId}/hero), a SidekickId a hozzá tartozó sidekick.</summary>
public record HeroOption(string Id, string DisplayName, string SidekickId);

public static class HeroCatalog
{
    // FIGYELEM: az Id-k és a sidekick nevek egyezzenek a Firestore "heroes" gyűjtemény / CharacterDef azonosítóival.
    public static readonly IReadOnlyList<HeroOption> All = new[]
    {
        new HeroOption("Arthur", "King Arthur", "Merlin"),
        new HeroOption("Medusa", "Medusa", "Harpies"),
    };

    public static HeroOption? Find(string? id) => All.FirstOrDefault(h => h.Id == id);
}