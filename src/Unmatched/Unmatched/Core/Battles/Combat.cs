using Unmatched.Core.Cards;
using Unmatched.Core.Fighters;

namespace Unmatched.Core.Battles;

public enum CombatPhase
{
    Declared,       // támadó és célpont kiválasztva
    AwaitingCards,  // mindkét fél lapot választ (titokban, egyszerre)
    Revealed,       // lapok felfordítva
    Immediately,
    DuringCombat,
    Damage,
    AfterCombat,
    Done
}

public class Combat
{
    public Fighter Attacker { get; }
    public Fighter Defender { get; }
    public Card? AttackCard { get; set; }
    public Card? DefenseCard { get; set; }   // null = nincs védekezés
    public CombatPhase Phase { get; internal set; } = CombatPhase.Declared;
    public int AttackValue { get; set; }
    public int DefenseValue { get; set; }
    public int DamageDealt { get; internal set; }
    public bool Cancelled { get; set; }      // egyes effektek megszakítják a támadást

    /// <summary>"Prevent all damage": a harc végén nem jár sebzés (pl. Bewilderment).</summary>
    public bool DamagePrevented { get; set; }

    /// <summary>Azok a lapok, amelyeknek a hatásait semmissé tették (pl. Feint). Ezek hatásai nem futnak le.</summary>
    public HashSet<Card> CancelledCards { get; } = new();

    /// <summary>
    /// Megnyerte-e a harcot a harcos? A támadó, ha sebzést okozott; a védő, ha nem kapott sebzést.
    /// A sebzés kiszámítása után (AfterCombat) értelmezett. SZABÁLY-ELLENŐRZÉS.
    /// </summary>
    public bool HasWon(Fighter fighter) => fighter == Attacker ? DamageDealt > 0 : DamageDealt == 0;

    public Combat(Fighter attacker, Fighter defender)
    {
        Attacker = attacker;
        Defender = defender;
    }
}
