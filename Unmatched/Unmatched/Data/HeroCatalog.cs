namespace Unmatched.Data;

/// <summary>
/// Egy választható hős.
/// Id: ez kerül a szobába (users/{userId}/hero). SidekickId: a hozzá tartozó sidekick.
/// ImageFolder: a kép mappája az Unmatched-Character-Object\card_images alatt.
/// ImageName: a képfájl neve kiterjesztés nélkül (a kiterjesztés png/jpg/jpeg/bmp/gif lehet).
/// </summary>
public record HeroOption(string Id, string DisplayName, string SidekickId, string ImageFolder, string ImageName);

public static class HeroCatalog
{
    // FIGYELEM: az Id-k és a sidekick nevek egyezzenek a Firestore "heroes" gyűjtemény / CharacterDef azonosítóival.
    public static readonly IReadOnlyList<HeroOption> All = new[]
    {
        new HeroOption("Arthur", "King Arthur", "Merlin", ImageFolder: "king_arthur", ImageName: "Arthur"),
        new HeroOption("Medusa", "Medusa", "Harpies", ImageFolder: "medusa", ImageName: "Meduza"),
    };

    public static HeroOption? Find(string? id) => All.FirstOrDefault(h => h.Id == id);
}