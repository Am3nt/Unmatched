using Unmatched.Core.Board;
using Unmatched.Core.Cards;
using Unmatched.Core.Fighters;
using Unmatched.Core.Game;
using Unmatched.Core.Players;

namespace Unmatched.Data;

/// <summary>Egy résztvevő: a Key az azonosítója (pl. "local", "bot" vagy a felhasználó azonosítója), a HeroId a hős dokumentumának azonosítója (pl. "Arthur").</summary>
public record PlayerSetup(string Key, string Name, string HeroId);

public record GameSetupResult(GameState State, IReadOnlyDictionary<string, Player> PlayersByKey);

/// <summary>
/// Összerakja a játékot: betölti a hősök és a kártyák adatait, felépíti a hősöket, sidekickeket és paklikat
/// (CharacterFactory), kiteszi őket a pálya kezdőmezőire, és létrehozza a GameState-et.
///
/// Minden véletlen (keverés, kezdőjátékos, a játék közös véletlenforrása) a megadott "seed" szövegből és a résztvevők
/// kulcsából számolódik. Hálózati játéknál mindkét gépnek UGYANAZOKKAL a résztvevőkkel, UGYANABBAN a sorrendben kell
/// meghívnia, hogy ugyanazt a kezdőállapotot kapják.
/// </summary>
public static class GameSetup
{
    // SZABÁLY-ELLENŐRZÉS: a kézlimit (a Hero.MaxHandSize ez alapján dönt a Manőver során).
    private const int MaxHandSize = 7;

    // SZABÁLY-ELLENŐRZÉS: melyik ◆ jelölőre kerül az 1., illetve a 2. játékos hőse és sidekickje.
    private static readonly int[] HeroMarkers = { 1, 2 };
    private static readonly int[] SidekickMarkers = { 3, 4 };

    /// <summary>A hősök és a kártyák adatait a Firestore-ból tölti be, majd felépíti a játékot.</summary>
    public static async Task<GameSetupResult> CreateAsync(MapLayout map, IReadOnlyList<PlayerSetup> setups, string seed)
    {
        var cards = await CardCatalog.GetAsync();

        var heroes = new Dictionary<string, HeroRecord>();
        foreach (var setup in setups)
            if (!string.IsNullOrWhiteSpace(setup.HeroId) && !heroes.ContainsKey(setup.HeroId))
                heroes[setup.HeroId] = await FirestoreHeroSource.FetchAsync(setup.HeroId);

        return Build(map, setups, seed, id => heroes[id], cards.DeckFor);
    }

    /// <summary>A játék felépítése már betöltött adatokból (ez a hálózat nélkül is tesztelhető rész).</summary>
    public static GameSetupResult Build(MapLayout map, IReadOnlyList<PlayerSetup> setups, string seed,
        Func<string, HeroRecord> heroOf, Func<string, IReadOnlyList<CardDef>> deckOf)
    {
        if (setups.Count != 2)
            throw new ArgumentException("Pontosan két játékos kell.", nameof(setups));

        var players = new List<Player>();
        var byKey = new Dictionary<string, Player>();

        for (int i = 0; i < setups.Count; i++)
        {
            var setup = setups[i];
            if (string.IsNullOrWhiteSpace(setup.HeroId))
                throw new InvalidOperationException($"{setup.Name} játékosnak nincs kiválasztott hőse.");

            var deck = deckOf(setup.HeroId);
            if (deck.Count == 0)
                throw new InvalidOperationException($"A(z) {setup.HeroId} hőshöz nem található kártya.");

            var player = new Player(setup.Name);
            var rng = new Random(DeckBuilder.SeedFrom($"{seed}:{setup.Key}"));
            var hero = CharacterFactory.Create(ToCharacterDef(heroOf(setup.HeroId), deck), player, rng);
            hero.Ability = HeroAbilityRegistry.For(setup.HeroId);

            PlaceFighters(map, hero, i);

            players.Add(player);
            byKey[setup.Key] = player;
        }

        // Ki kezd: a seedből számolva, mindkét gépen ugyanaz.
        if ((DeckBuilder.SeedFrom(seed) & 1) == 1) players.Reverse();

        var state = new GameState(map.Board, players, new Random(DeckBuilder.SeedFrom($"{seed}:game")));
        return new GameSetupResult(state, byKey);
    }

    private static CharacterDef ToCharacterDef(HeroRecord hero, IReadOnlyList<CardDef> deck)
    {
        var heroStats = new FighterDef(hero.HeroId, hero.Health, hero.MoveValue, hero.IsRanged);
        var sk = hero.Sidekick;
        var sidekick = new SidekickDef(new FighterDef(sk.Name, sk.Health, sk.MoveValue, sk.IsRanged), sk.Quantity);
        return new CharacterDef(hero.HeroId, heroStats, MaxHandSize, sidekick, deck);
    }

    // ---------- kezdőpozíciók ----------

    private static void PlaceFighters(MapLayout map, Hero hero, int playerIndex)
    {
        map.Board.Place(hero, Marker(map, HeroMarkers[playerIndex]));

        // Az első sidekick a jelölőre kerül, a többi (pl. Medusa további hárpiái) a legközelebbi szabad mezőre.
        var start = Marker(map, SidekickMarkers[playerIndex]);
        foreach (var sidekick in hero.Sidekicks)
            map.Board.Place(sidekick, NearestFree(start));
    }

    private static Space Marker(MapLayout map, int number) =>
        map.StartMarkers.TryGetValue(number, out var space)
            ? space
            : throw new InvalidOperationException($"A pálya layoutjában nincs ◆{number} kezdőjelölő.");

    /// <summary>A kiinduló mezőtől szélességi kereséssel a legközelebbi üres mező (a sorrend determinisztikus).</summary>
    private static Space NearestFree(Space start)
    {
        var seen = new HashSet<Space> { start };
        var queue = new Queue<Space>();
        queue.Enqueue(start);

        while (queue.Count > 0)
        {
            var space = queue.Dequeue();
            if (space.Occupant == null) return space;

            foreach (var next in space.Adjacent.OrderBy(s => s.Id))
                if (seen.Add(next)) queue.Enqueue(next);
        }
        throw new InvalidOperationException("Nincs szabad mező a kezdőpozícióhoz.");
    }
}
