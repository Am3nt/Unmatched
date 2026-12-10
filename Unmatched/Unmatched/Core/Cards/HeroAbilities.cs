using Unmatched.Core.Battles;
using Unmatched.Core.Fighters;
using Unmatched.Core.Game;

namespace Unmatched.Core.Cards;

/// <summary>A hős különleges képessége (a heroes/{hős} dokumentum effect_text mezője szerint).</summary>
public interface IHeroAbility
{
    /// <summary>
    /// A harc "DURING COMBAT" lépésében fut le, mindkét résztvevő harcosra (hívás előtt a motor megnézi, hogy hős-e).
    /// A képesség dönti el, hogy az adott helyzetben érinti-e a harcost.
    /// </summary>
    Task DuringCombatAsync(Combat combat, GameState state, Fighter owner, IPlayerInput input);
}

/// <summary>
/// King Arthur: "When King Arthur attacks, you may BOOST that attack."
/// FIGYELEM: a szöveg a Firestore effect_text mezőjének eleje ("When King Arthur a...") és a Noble Sacrifice lap szövege
/// ("in addition to any boost from King Arthur's special ability") alapján készült; a teljes szöveggel egyeztetendő.
/// </summary>
public class ArthurAbility : IHeroAbility
{
    public Task DuringCombatAsync(Combat combat, GameState state, Fighter owner, IPlayerInput input) =>
        new BoostAttack().ApplyAsync(combat, state, owner, input);   // csak akkor tesz valamit, ha a hős a támadó
}

public static class HeroAbilityRegistry
{
    /// <summary>A hős képessége a dokumentum azonosítója szerint. Medusa képessége még nincs megírva (a szöveg kell hozzá).</summary>
    public static IHeroAbility? For(string heroId) => heroId.Trim().ToUpperInvariant() switch
    {
        "ARTHUR" => new ArthurAbility(),
        _ => null
    };
}
