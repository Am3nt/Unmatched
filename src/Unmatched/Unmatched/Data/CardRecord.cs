using Unmatched.Core.Cards;

namespace Unmatched.Data;

/// <summary>
/// Egy kártya a Firestore-ban tárolt alakjában. Mezők: hero_id, title, type, combat_value, boost_value,
/// deck_quantity, effect_text, whos_card.
/// </summary>
/// <param name="HeroId">Melyik hős paklijába tartozik (pl. "Arthur").</param>
/// <param name="Title">A lap neve (pl. "EXCALIBUR").</param>
/// <param name="Type">Attack / Defense / Versatile / Scheme.</param>
/// <param name="CombatValue">A harci érték (combat_value).</param>
/// <param name="BoostValue">A mozgás-boost értéke (boost_value).</param>
/// <param name="DeckQuantity">Hány példány van belőle a pakliban (deck_quantity).</param>
/// <param name="EffectText">A szabályszöveg (effect_text), lehet üres.</param>
/// <param name="User">Ki játszhatja ki (whos_card): 0 bárki, 1 a hős, 2 a sidekick.</param>
public record CardRecord(
    string HeroId,
    string Title,
    CardType Type,
    int CombatValue,
    int BoostValue,
    int DeckQuantity,
    string EffectText,
    CardUser User)
{
    /// <summary>A játékmotor kártyaleírója. A lap hatásait a CardEffectRegistry adja lapcím szerint.</summary>
    public CardDef ToCardDef()
    {
        var (combat, scheme) = CardEffectRegistry.For(Title, Type);
        return new CardDef(
            Name: Title,
            Type: Type,
            Value: CombatValue,
            Boost: BoostValue,
            Count: DeckQuantity,
            Effects: combat,
            SchemeEffects: scheme,
            EffectText: EffectText,
            User: User,
            HeroId: HeroId);
    }
}
