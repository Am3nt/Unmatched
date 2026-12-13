using Unmatched.Core.Cards;
using Unmatched.Core.Players;

namespace Unmatched.Data;

public static class DeckBuilder
{
    /// <summary>
    /// A játékos húzópaklijába teszi a lapokat (minden lapot Count példányban), megkeveri, és kioszt kezdőkezet.
    /// A pakli teteje a DrawPile vége (lásd Player.DrawOne).
    /// </summary>
    public static void Build(Player player, IEnumerable<CardDef> deck, Random rng, int startingHandSize = 5)
    {
        foreach (var cd in deck)
        {
            for (int i = 0; i < cd.Count; i++)
            {
                // Minden példány saját effekt-példányokat kap (a Func miatt).
                player.DrawPile.Add(new Card
                {
                    Name = cd.Name,
                    Type = cd.Type,
                    Value = cd.Value,
                    Boost = cd.Boost,
                    Effects = cd.Effects?.Invoke() ?? Array.Empty<ICardEffect>(),
                    SchemeEffects = cd.SchemeEffects?.Invoke() ?? Array.Empty<ISchemeEffect>(),
                    EffectText = cd.EffectText,
                    User = cd.User,
                    HeroId = cd.HeroId,
                    Owner = player
                });
            }
        }

        player.Shuffle(rng);
        for (int i = 0; i < startingHandSize; i++)
            player.DrawOne();
    }

    /// <summary>
    /// Szövegből mindig ugyanazt a számot adja (minden gépen, minden futáskor). Ezzel a mindkét gép
    /// ugyanúgy keveri meg a paklit, pl. SeedFrom($"{szobakód}:{userId}"). A string.GetHashCode() erre nem jó,
    /// mert futásonként más értéket ad.
    /// </summary>
    public static int SeedFrom(string text)
    {
        unchecked
        {
            uint hash = 2166136261;   // FNV-1a
            foreach (char c in text)
            {
                hash ^= c;
                hash *= 16777619;
            }
            return (int)hash;
        }
    }
}
