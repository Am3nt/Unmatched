using Unmatched.Core.Cards;
using Unmatched.Core.Fighters;
using Unmatched.Core.Players;

namespace Unmatched.Data;

public static class CharacterFactory
{
    /// <summary>Létrehozza a hőst, a sidekickeket és a megkevert paklit, majd kioszt kezdőkezet. A lerakásról (Board) a hívó gondoskodik.</summary>
    public static Hero Create(CharacterDef def, Player player, Random rng, int startingHandSize = 5)
    {
        var hero = new Hero(def.Hero.Name, player, def.Hero.Health, def.Hero.MoveValue,
                            def.Hero.IsRanged, def.MaxHandSize);

        var sk = def.Sidekick;
        for (int i = 0; i < sk.Count; i++)
        {
            string name = sk.Count > 1 ? $"{sk.Stats.Name} {i + 1}" : sk.Stats.Name;
            new Sidekick(name, hero, sk.Stats.Health, sk.Stats.MoveValue, sk.Stats.IsRanged);
        }

        // A pakli felépítése, megkeverése és a kezdőkéz kiosztása egy helyen történik.
        DeckBuilder.Build(player, def.Deck, rng, startingHandSize);
        return hero;
    }
}
