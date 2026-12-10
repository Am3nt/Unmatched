using Unmatched.Core.Battles;
using Unmatched.Core.Board;
using Unmatched.Core.Fighters;
using Unmatched.Core.Game;
using Unmatched.Core.Players;

namespace Unmatched.Core.Cards;

// A lapok hatásai a kártyaképeken olvasható szabályszövegek szerint (Arthur és Medusa paklija).
// Harci hatások: ICardEffect (Immediately / DuringCombat / AfterCombat). Sémák: ISchemeEffect.
// SZABÁLY-ELLENŐRZÉS: "megnyerte a harcot": a támadó, ha sebzést okozott; a védő, ha nem kapott sebzést (Combat.HasWon).

internal static class EffectHelpers
{
    public static Fighter Opposing(Combat c, Fighter owner) => owner == c.Attacker ? c.Defender : c.Attacker;

    /// <summary>Minden megadott harcost mozgathat a választó játékos (tetszőleges sorrendben, legfeljebb N mezőt).</summary>
    public static async Task MoveEachAsync(GameState state, IEnumerable<Fighter> fighters, int spaces,
        IPlayerInput input, Player chooser, bool throughEnemies)
    {
        var remaining = fighters.Where(f => !f.IsDefeated).ToList();
        while (remaining.Count > 0)
        {
            var fighter = remaining.Count == 1
                ? remaining[0]
                : await input.ChooseFighterAsync(chooser, remaining, "Melyik harcost mozgatod?");
            if (!remaining.Contains(fighter)) throw new InvalidOperationException("Érvénytelen harcos.");

            remaining.Remove(fighter);
            await state.RequestMoveAsync(fighter, spaces, input, chooser, throughEnemies);
        }
    }
}

// =====================================================================================================
//  Harci hatások
// =====================================================================================================

/// <summary>AFTER COMBAT: húzz N lapot; ha megnyerted a harcot, M lapot. (Regroup 1/2, Snipe 1/1, Aid of Morgana 2/2, Aid the Chosen One 0/2)</summary>
public class DrawAfterCombat : ICardEffect
{
    private readonly int _base;
    private readonly int _ifWon;

    public DrawAfterCombat(int baseCards, int ifWonCards)
    {
        _base = baseCards;
        _ifWon = ifWonCards;
    }

    public EffectTiming Timing => EffectTiming.AfterCombat;

    public Task ApplyAsync(Combat c, GameState s, Fighter owner, IPlayerInput input)
    {
        int count = c.HasWon(owner) ? _ifWon : _base;
        if (count <= 0) return Task.CompletedTask;

        s.Log($"{owner.Owner.Name} {count} lapot húz.");
        s.Draw(owner.Owner, count);
        return Task.CompletedTask;
    }
}

/// <summary>IMMEDIATELY: semmissé teszi az ellenfél lapjának minden hatását. (Feint)</summary>
public class CancelOpponentCardEffects : ICardEffect
{
    public EffectTiming Timing => EffectTiming.Immediately;

    public Task ApplyAsync(Combat c, GameState s, Fighter owner, IPlayerInput input)
    {
        var opposingCard = owner == c.Attacker ? c.DefenseCard : c.AttackCard;
        if (opposingCard == null) return Task.CompletedTask;

        c.CancelledCards.Add(opposingCard);
        s.Log($"{owner.Name} lapja semmissé teszi az ellenfél lapjának hatásait ({opposingCard.Name}).");
        return Task.CompletedTask;
    }
}

/// <summary>DURING COMBAT: ha a harcosod ebben a körben más mezőn kezdett, a lap értéke a megadott szám. (Momentous Shift: 5)</summary>
public class ValueIfMovedThisTurn : ICardEffect
{
    private readonly int _newValue;

    public ValueIfMovedThisTurn(int newValue) { _newValue = newValue; }

    public EffectTiming Timing => EffectTiming.DuringCombat;

    public Task ApplyAsync(Combat c, GameState s, Fighter owner, IPlayerInput input)
    {
        var start = s.TurnStartSpace(owner);
        if (start == null || owner.Space == start) return Task.CompletedTask;   // nem mozdult el a kör kezdete óta

        bool attacking = owner == c.Attacker;
        var card = attacking ? c.AttackCard : c.DefenseCard;
        if (card == null) return Task.CompletedTask;

        int delta = _newValue - card.Value;
        if (attacking) c.AttackValue += delta; else c.DefenseValue += delta;
        s.Log($"{owner.Name} lapjának értéke {_newValue} lesz.");
        return Task.CompletedTask;
    }
}

/// <summary>DURING COMBAT: boostolhatod ezt a támadást: egy lap eldobásával a lap boost értéke hozzáadódik. (Noble Sacrifice, Second Shot)</summary>
public class BoostAttack : ICardEffect
{
    public EffectTiming Timing => EffectTiming.DuringCombat;

    public async Task ApplyAsync(Combat c, GameState s, Fighter owner, IPlayerInput input)
    {
        if (owner != c.Attacker) return;

        var player = owner.Owner;
        if (player.Hand.Count == 0) return;

        var card = await input.ChooseBoostCardAsync(player, player.Hand.ToList());
        if (card == null) return;
        if (!player.Hand.Contains(card)) throw new InvalidOperationException("Érvénytelen lap.");

        s.Discard(player, card);
        c.AttackValue += card.Boost;
        s.Log($"{player.Name} boostolja a támadást: +{card.Boost} ({card.Name}).");
    }
}

/// <summary>AFTER COMBAT: az ellenfél eldob N lapot (ő választja ki, melyiket). (Clutching Claws, Hiss and Slither)</summary>
public class OpponentDiscards : ICardEffect
{
    private readonly int _count;

    public OpponentDiscards(int count) { _count = count; }

    public EffectTiming Timing => EffectTiming.AfterCombat;

    public async Task ApplyAsync(Combat c, GameState s, Fighter owner, IPlayerInput input)
    {
        var opponent = EffectHelpers.Opposing(c, owner).Owner;

        for (int i = 0; i < _count && opponent.Hand.Count > 0; i++)
        {
            var card = await input.ChooseCardAsync(opponent, opponent.Hand.ToList(),
                "Dobj el egy lapot (az ellenfél lapjának hatása).");
            if (!opponent.Hand.Contains(card)) throw new InvalidOperationException("Érvénytelen lap.");

            s.Discard(opponent, card);
            s.Log($"{opponent.Name} eldobja: {card.Name}.");
        }
    }
}

/// <summary>AFTER COMBAT: ha a harcos élete a küszöb alatt vagy azon van, de nem esett el, az élete a megadott érték. (The Holy Grail: 4 vagy kevesebb -> 8)</summary>
public class RestoreHealthIfLow : ICardEffect
{
    private readonly int _threshold;
    private readonly int _target;

    public RestoreHealthIfLow(int threshold, int target)
    {
        _threshold = threshold;
        _target = target;
    }

    public EffectTiming Timing => EffectTiming.AfterCombat;

    public Task ApplyAsync(Combat c, GameState s, Fighter owner, IPlayerInput input)
    {
        if (!owner.IsDefeated && owner.CurrentHealth <= _threshold && owner.CurrentHealth < _target)
            s.Heal(owner, _target - owner.CurrentHealth);
        return Task.CompletedTask;
    }
}

/// <summary>AFTER COMBAT: ha megnyerted a harcot, N sebzést okozol a szemben álló harcosnak. (Gaze of Stone: 8)</summary>
public class DealDamageIfWon : ICardEffect
{
    private readonly int _amount;

    public DealDamageIfWon(int amount) { _amount = amount; }

    public EffectTiming Timing => EffectTiming.AfterCombat;

    public Task ApplyAsync(Combat c, GameState s, Fighter owner, IPlayerInput input)
    {
        if (c.HasWon(owner))
            s.DealDamage(EffectHelpers.Opposing(c, owner), _amount);
        return Task.CompletedTask;
    }
}

/// <summary>AFTER COMBAT: ha megnyerted a harcot, a harcban részt vevő egyik harcost (bármelyik oldalról) mozgathatod N mezőt. (Skirmish: 2)</summary>
public class MoveEitherFighterIfWon : ICardEffect
{
    private readonly int _spaces;

    public MoveEitherFighterIfWon(int spaces) { _spaces = spaces; }

    public EffectTiming Timing => EffectTiming.AfterCombat;

    public async Task ApplyAsync(Combat c, GameState s, Fighter owner, IPlayerInput input)
    {
        if (!c.HasWon(owner)) return;

        var candidates = new[] { c.Attacker, c.Defender }.Where(f => !f.IsDefeated).ToList();
        if (candidates.Count == 0) return;

        var chosen = candidates.Count == 1
            ? candidates[0]
            : await input.ChooseFighterAsync(owner.Owner, candidates, $"Melyik harcost mozgatod (legfeljebb {_spaces} mezőt)?");
        if (!candidates.Contains(chosen)) throw new InvalidOperationException("Érvénytelen harcos.");

        // A mozgás helyét a lap tulajdonosa választja, akkor is, ha az ellenséges harcost mozgatja.
        await s.RequestMoveAsync(chosen, _spaces, input, owner.Owner);
    }
}

/// <summary>DURING COMBAT: minden sebzést megelőz. (Bewilderment)</summary>
public class PreventDamage : ICardEffect
{
    public EffectTiming Timing => EffectTiming.DuringCombat;

    public Task ApplyAsync(Combat c, GameState s, Fighter owner, IPlayerInput input)
    {
        c.DamagePrevented = true;
        s.Log("Minden sebzés megelőzve.");
        return Task.CompletedTask;
    }
}

/// <summary>AFTER COMBAT: a lap tulajdonosa bármelyik üres mezőre áthelyezheti magát. (Bewilderment: Merlin)</summary>
public class PlaceAnywhereAfterCombat : ICardEffect
{
    public EffectTiming Timing => EffectTiming.AfterCombat;

    public async Task ApplyAsync(Combat c, GameState s, Fighter owner, IPlayerInput input)
    {
        var empty = s.Board.Spaces.Where(space => space.Occupant == null).ToList();
        if (empty.Count == 0) return;

        var target = await input.ChooseTargetSpaceAsync(owner.Owner,
            $"{owner.Name} elhelyezhető bármelyik üres mezőre", empty, optional: true);
        if (target != null) s.Move(owner, target);
    }
}

/// <summary>AFTER COMBAT: minden élő hárpia mozoghat legfeljebb N mezőt. (The Hounds of Mighty Zeus: 3)</summary>
public class MoveEachHarpyAfterCombat : ICardEffect
{
    private readonly int _spaces;

    public MoveEachHarpyAfterCombat(int spaces) { _spaces = spaces; }

    public EffectTiming Timing => EffectTiming.AfterCombat;

    public Task ApplyAsync(Combat c, GameState s, Fighter owner, IPlayerInput input)
    {
        var harpies = owner.Owner.Hero.Sidekicks.Where(h => !h.IsDefeated).Cast<Fighter>();
        return EffectHelpers.MoveEachAsync(s, harpies, _spaces, input, owner.Owner, throughEnemies: false);
    }
}

// =====================================================================================================
//  Sémák
// =====================================================================================================

/// <summary>Keresd meg a pakliban és a dobópakliban az EXCALIBUR lapot, tedd a kezedbe; keverd meg a paklit. (The Lady of the Lake)</summary>
public class LadyOfTheLake : ISchemeEffect
{
    private const string CardName = "EXCALIBUR";

    public Task ApplyAsync(GameState s, Fighter owner, IPlayerInput input)
    {
        var player = owner.Owner;

        var card = player.DrawPile.FirstOrDefault(IsExcalibur);
        if (card != null) player.DrawPile.Remove(card);
        else
        {
            card = player.DiscardPile.FirstOrDefault(IsExcalibur);
            if (card != null) player.DiscardPile.Remove(card);
        }

        if (card == null)
        {
            s.Log("Az EXCALIBUR lap nem található a pakliban és a dobópakliban.");
            return Task.CompletedTask;
        }

        player.Hand.Add(card);
        s.Log($"{player.Name} a kezébe veszi az EXCALIBUR lapot.");
        player.Shuffle(s.Rng);   // a paklit átkutattuk, ezért megkeverjük
        return Task.CompletedTask;
    }

    private static bool IsExcalibur(Card c) => string.Equals(c.Name, CardName, StringComparison.OrdinalIgnoreCase);
}

/// <summary>Minden harcos (az ellenfeleket is) mozoghat legfeljebb N mezőt; a mozgatást a lap kijátszója irányítja. (Command the Storms: 3)</summary>
public class CommandTheStorms : ISchemeEffect
{
    private readonly int _spaces;

    public CommandTheStorms(int spaces) { _spaces = spaces; }

    public Task ApplyAsync(GameState s, Fighter owner, IPlayerInput input)
    {
        var everyone = s.Players.SelectMany(p => p.AliveFighters).ToList();
        return EffectHelpers.MoveEachAsync(s, everyone, _spaces, input, owner.Owner, throughEnemies: false);
    }
}

/// <summary>
/// Nézd meg a pakli felső 4 lapját: 2-t vegyél a kezedbe, a másik 2-t tetszőleges sorrendben tedd vissza a pakli tetejére. (Prophecy)
/// A lapokat felugró ablak mutatja, mert nincsenek a kézben.
/// </summary>
public class Prophecy : ISchemeEffect
{
    public async Task ApplyAsync(GameState s, Fighter owner, IPlayerInput input)
    {
        var player = owner.Owner;
        int count = Math.Min(4, player.DrawPile.Count);
        if (count == 0) return;

        // A pakli teteje a lista vége: a legfelső lap van elöl.
        var top = player.DrawPile.Skip(player.DrawPile.Count - count).Reverse().ToList();
        player.DrawPile.RemoveRange(player.DrawPile.Count - count, count);

        int toTake = Math.Min(2, top.Count);
        for (int i = 0; i < toTake; i++)
        {
            var card = await input.ChooseCardAsync(player, top.ToList(),
                $"Prophecy: válassz egy lapot a kezedbe ({i + 1}/{toTake}).");
            if (!top.Contains(card)) throw new InvalidOperationException("Érvénytelen lap.");

            top.Remove(card);
            player.Hand.Add(card);
        }

        // A maradék visszakerül a pakli tetejére; a legfelülre kerülő lapot a játékos választja.
        if (top.Count == 2)
        {
            var onTop = await input.ChooseCardAsync(player, top.ToList(), "Prophecy: melyik lap kerüljön legfelülre?");
            if (!top.Contains(onTop)) throw new InvalidOperationException("Érvénytelen lap.");

            player.DrawPile.Add(top.First(card => card != onTop));
            player.DrawPile.Add(onTop);
        }
        else
        {
            player.DrawPile.AddRange(top);
        }

        s.Log($"{player.Name} {toTake} lapot a kezébe vesz a pakli tetejéről.");
    }
}

/// <summary>
/// Válassz egy mezőt Merlin zónájában: 2 sebzés az ott álló és egy szomszédos mezőn álló ellenséges harcosnak.
/// Ha legalább egy harcos elesik, húzz 1 lapot. (Restless Spirits)
/// </summary>
public class RestlessSpirits : ISchemeEffect
{
    private const int Damage = 2;

    public async Task ApplyAsync(GameState s, Fighter owner, IPlayerInput input)
    {
        var zone = s.Board.SpacesInZoneOf(owner).ToList();
        if (zone.Count == 0) return;

        var first = await input.ChooseTargetSpaceAsync(owner.Owner,
            $"Válassz egy mezőt {owner.Name} zónájában", zone, optional: false);
        if (first == null) return;

        var adjacent = first.Adjacent.OrderBy(space => space.Id).ToList();
        var second = adjacent.Count == 0
            ? null
            : await input.ChooseTargetSpaceAsync(owner.Owner, "Válassz egy szomszédos mezőt is", adjacent, optional: true);

        var spaces = new List<Space> { first };
        if (second != null) spaces.Add(second);

        bool anyDefeated = false;
        foreach (var space in spaces)
        {
            if (space.Occupant is Fighter target && target.Owner != owner.Owner && !target.IsDefeated)
            {
                s.DealDamage(target, Damage);
                if (target.IsDefeated) anyDefeated = true;
            }
        }

        if (anyDefeated)
        {
            s.Log($"{owner.Owner.Name} 1 lapot húz.");
            s.Draw(owner.Owner, 1);
        }
    }
}

/// <summary>
/// Minden saját harcosod mozoghat legfeljebb N mezőt (ellenséges harcosokon át is); ezután egy legyőzött hárpia
/// visszatér Medusa zónájának bármelyik üres mezőjére. (Winged Frenzy)
/// </summary>
public class WingedFrenzy : ISchemeEffect
{
    private readonly int _spaces;

    public WingedFrenzy(int spaces) { _spaces = spaces; }

    public async Task ApplyAsync(GameState s, Fighter owner, IPlayerInput input)
    {
        var player = owner.Owner;
        await EffectHelpers.MoveEachAsync(s, player.AliveFighters.ToList(), _spaces, input, player, throughEnemies: true);

        var harpy = player.Hero.Sidekicks.FirstOrDefault(h => h.IsDefeated);
        if (harpy == null || player.Hero.IsDefeated) return;

        var spaces = s.Board.SpacesInZoneOf(player.Hero).Where(space => space.Occupant == null).ToList();
        if (spaces.Count == 0) return;

        var target = await input.ChooseTargetSpaceAsync(player,
            $"Hová térjen vissza a legyőzött hárpia? ({player.Hero.Name} zónájában)", spaces, optional: false);
        if (target == null) return;

        harpy.Revive();
        s.Board.Place(harpy, target);
        s.Log($"{harpy.Name} visszatér a pályára ({target}).");
    }
}

/// <summary>N sebzés a hős zónájában álló bármelyik egy harcosnak. (A Momentary Glance: 2, Medusa zónájában)</summary>
public class DamageInZone : ISchemeEffect
{
    private readonly int _amount;

    public DamageInZone(int amount) { _amount = amount; }

    public async Task ApplyAsync(GameState s, Fighter owner, IPlayerInput input)
    {
        var targets = s.Board.FightersIn(s.Board.SpacesInZoneOf(owner)).ToList();
        if (targets.Count == 0) return;

        var target = targets.Count == 1
            ? targets[0]
            : await input.ChooseFighterAsync(owner.Owner, targets, $"Melyik harcosnak okozol {_amount} sebzést?");
        if (!targets.Contains(target)) throw new InvalidOperationException("Érvénytelen harcos.");

        s.DealDamage(target, _amount);
    }
}

// =====================================================================================================
//  A lapok és hatásaik összerendelése (lapcím szerint)
// =====================================================================================================

/// <summary>Melyik lapnak milyen hatása van. A cím a Firestore "title" mezője; a kis- és nagybetű nem számít.</summary>
public static class CardEffectRegistry
{
    private record Entry(Func<ICardEffect[]>? Combat, Func<ISchemeEffect[]>? Scheme);

    private static Entry Combat(Func<ICardEffect[]> effects) => new(effects, null);
    private static Entry Scheme(Func<ISchemeEffect[]> effects) => new(null, effects);

    private static readonly Dictionary<string, Entry> Entries = new(StringComparer.OrdinalIgnoreCase)
    {
        // ---- bármelyik hős paklijában ----
        ["FEINT"] = Combat(() => new ICardEffect[] { new CancelOpponentCardEffects() }),
        ["MOMENTOUS SHIFT"] = Combat(() => new ICardEffect[] { new ValueIfMovedThisTurn(5) }),
        ["REGROUP"] = Combat(() => new ICardEffect[] { new DrawAfterCombat(1, 2) }),
        ["SKIRMISH"] = Combat(() => new ICardEffect[] { new MoveEitherFighterIfWon(2) }),
        ["SWIFT STRIKE"] = Combat(() => new ICardEffect[] { new MoveAfterCombat(4) }),
        ["DASH"] = Combat(() => new ICardEffect[] { new MoveAfterCombat(3) }),
        ["SNIPE"] = Combat(() => new ICardEffect[] { new DrawAfterCombat(1, 1) }),
        ["WINGED FRENZY"] = Scheme(() => new ISchemeEffect[] { new WingedFrenzy(3) }),

        // ---- King Arthur ----
        ["DIVINE INTERVENTION"] = Combat(() => new ICardEffect[] { new MoveAfterCombat(5) }),
        ["DIVINE INVENTION"] = Combat(() => new ICardEffect[] { new MoveAfterCombat(5) }),   // a képfájl elírt neve miatt
        ["EXCALIBUR"] = Combat(() => Array.Empty<ICardEffect>()),
        ["NOBLE SACRIFICE"] = Combat(() => new ICardEffect[] { new BoostAttack() }),
        ["THE AID OF MORGANA"] = Combat(() => new ICardEffect[] { new DrawAfterCombat(2, 2) }),
        ["THE HOLY GRAIL"] = Combat(() => new ICardEffect[] { new RestoreHealthIfLow(4, 8) }),
        ["THE LADY OF THE LAKE"] = Scheme(() => new ISchemeEffect[] { new LadyOfTheLake() }),

        // ---- Merlin ----
        ["AID THE CHOSEN ONE"] = Combat(() => new ICardEffect[] { new DrawAfterCombat(0, 2) }),
        ["BEWILDERMENT"] = Combat(() => new ICardEffect[] { new PreventDamage(), new PlaceAnywhereAfterCombat() }),
        ["COMMAND THE STORMS"] = Scheme(() => new ISchemeEffect[] { new CommandTheStorms(3) }),
        ["PROPHECY"] = Scheme(() => new ISchemeEffect[] { new Prophecy() }),
        ["RESTLESS SPIRITS"] = Scheme(() => new ISchemeEffect[] { new RestlessSpirits() }),

        // ---- Medusa ----
        ["GAZE OF STONE"] = Combat(() => new ICardEffect[] { new DealDamageIfWon(8) }),
        ["HISS AND SLITHER"] = Combat(() => new ICardEffect[] { new OpponentDiscards(1) }),
        ["SECOND SHOT"] = Combat(() => new ICardEffect[] { new BoostAttack() }),
        ["A MOMENTARY GLANCE"] = Scheme(() => new ISchemeEffect[] { new DamageInZone(2) }),

        // ---- Harpy ----
        ["CLUTCHING CLAWS"] = Combat(() => new ICardEffect[] { new OpponentDiscards(1) }),
        ["THE HOUNDS OF MIGHTY ZEUS"] = Combat(() => new ICardEffect[] { new MoveEachHarpyAfterCombat(3) }),
    };

    /// <summary>A lap hatásainak gyártói (harci és séma). Ismeretlen címnél mindkettő null (a lap csak az értékét adja).</summary>
    public static (Func<ICardEffect[]>? Combat, Func<ISchemeEffect[]>? Scheme) For(string title, CardType type)
    {
        string key = string.Join(' ', title.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (!Entries.TryGetValue(key, out var entry)) return (null, null);

        // egy sémalap csak séma-, egy harci lap csak harci hatást kapjon
        return type == CardType.Scheme ? (null, entry.Scheme) : (entry.Combat, null);
    }
}
