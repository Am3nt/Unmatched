using Unmatched.Core.Fighters;
using Unmatched.Core.Players;

namespace Unmatched.Core.Cards;

public enum CardType { Attack, Defense, Versatile, Scheme }

/// <summary>Ki játszhatja ki a lapot (Firestore: whos_card): 0 = bárki, 1 = csak a hős, 2 = csak a sidekick.</summary>
public enum CardUser { Both = 0, Hero = 1, Sidekick = 2 }

public class Card
{
    public string Name { get; init; } = "";
    public CardType Type { get; init; }
    public int Value { get; init; }
    public int Boost { get; init; }

    /// <summary>A lap szabályszövege (Firestore: effect_text). Megjelenítésre; a tényleges hatás az Effects/SchemeEffects.</summary>
    public string EffectText { get; init; } = "";

    /// <summary>Melyik harcos játszhatja ki a lapot.</summary>
    public CardUser User { get; init; } = CardUser.Both;

    /// <summary>Melyik hős paklijához tartozik (Firestore: hero_id), pl. "Arthur". A kép kereséséhez is ez kell.</summary>
    public string HeroId { get; init; } = "";

    /// <summary>Harci effektek (Attack / Defense / Versatile lapokon).</summary>
    public IReadOnlyList<ICardEffect> Effects { get; init; } = Array.Empty<ICardEffect>();

    /// <summary>Séma effektek (Scheme lapokon).</summary>
    public IReadOnlyList<ISchemeEffect> SchemeEffects { get; init; } = Array.Empty<ISchemeEffect>();

    public Player? Owner { get; set; }

    public bool CanAttackWith => Type is CardType.Attack or CardType.Versatile;
    public bool CanDefendWith => Type is CardType.Defense or CardType.Versatile;

    /// <summary>Kijátszhatja-e ezt a lapot az adott harcos (hős vagy sidekick)?</summary>
    public bool CanBePlayedBy(Fighter fighter) => User switch
    {
        CardUser.Hero => fighter is Hero,
        CardUser.Sidekick => fighter is Sidekick,
        _ => true
    };

    public override string ToString() => Type == CardType.Scheme
        ? $"{Name} [Scheme, boost {Boost}]"
        : $"{Name} [{Type} {Value}, boost {Boost}]";
}
