using Unmatched.Core.Actions;
using Unmatched.Core.Board;
using Unmatched.Core.Cards;
using Unmatched.Core.Fighters;
using Unmatched.Core.Game;
using Unmatched.Core.Players;

namespace Unmatched.Input;

/// <summary>
/// Egyszerű gép-ellenfél: mindig a motor által megadott legális lehetőségek közül választ.
/// Szabályok: ha tud, többnyire támad; mozgáskor az ellenség felé lép; a legnagyobb értékű lappal támad és véd.
/// Minden döntés előtt rövid szünetet tart, hogy az ember lássa, mi történik.
/// </summary>
public class BotPlayerInput : IPlayerInput
{
    private readonly Random _rng;
    private readonly int _thinkMs;

    public BotPlayerInput(Random? rng = null, int thinkMs = 450)
    {
        _rng = rng ?? new Random();
        _thinkMs = thinkMs;
    }

    private Task Think() => _thinkMs > 0 ? Task.Delay(_thinkMs) : Task.CompletedTask;

    private T Pick<T>(IReadOnlyList<T> options) => options[_rng.Next(options.Count)];

    public async Task<IGameAction> ChooseActionAsync(Player player, IReadOnlyList<IGameAction> legal)
    {
        await Think();

        var attack = legal.FirstOrDefault(a => a.Type == ActionType.Attack);
        if (attack != null && _rng.NextDouble() < 0.75) return attack;
        return Pick(legal);
    }

    public async Task<Fighter> ChooseFighterAsync(Player player, IReadOnlyList<Fighter> options, string prompt)
    {
        await Think();
        return Pick(options);
    }

    public async Task<Fighter> ChooseTargetAsync(Player player, Fighter attacker, IReadOnlyList<Fighter> targets)
    {
        await Think();
        // a leggyengébbet támadja
        return targets.OrderBy(t => t.CurrentHealth).ThenBy(_ => _rng.Next()).First();
    }

    public async Task<Space?> ChooseSpaceAsync(Player player, Fighter fighter, IReadOnlyList<Space> options)
    {
        await Think();
        if (fighter.Space == null || options.Count == 0) return null;

        // Az a mező, ahonnan a legközelebb van az ellenség; ha a jelenlegi hely sem rosszabb, marad.
        int current = DistanceToEnemy(fighter.Space, player);
        var best = options.OrderBy(s => DistanceToEnemy(s, player)).ThenBy(_ => _rng.Next()).First();
        return DistanceToEnemy(best, player) < current ? best : null;
    }

    public async Task<Space?> ChooseTargetSpaceAsync(Player player, string prompt, IReadOnlyList<Space> options, bool optional)
    {
        await Think();
        return options.Count == 0 ? null : Pick(options);
    }

    public async Task<Card> ChooseAttackCardAsync(Player player, Fighter attacker, Fighter defender, IReadOnlyList<Card> legal)
    {
        await Think();
        return legal.OrderByDescending(c => c.Value).ThenBy(_ => _rng.Next()).First();
    }

    public async Task<Card?> ChooseDefenseCardAsync(Player player, Fighter defender, Fighter attacker, IReadOnlyList<Card> legal)
    {
        await Think();
        if (legal.Count == 0) return null;
        return legal.OrderByDescending(c => c.Value).ThenBy(_ => _rng.Next()).First();
    }

    public async Task<Card> ChooseCardAsync(Player player, IReadOnlyList<Card> options, string prompt)
    {
        await Think();

        // Eldobásnál ("Kézlimit: dobj el egy lapot", "Dobj el egy lapot ...") a leggyengébb lapot dobja.
        if (prompt.Contains("dobj el", StringComparison.OrdinalIgnoreCase))
            return options.OrderBy(c => c.Value + c.Boost).ThenBy(_ => _rng.Next()).First();

        return Pick(options);
    }

    public async Task<Card?> ChooseBoostCardAsync(Player player, IReadOnlyList<Card> hand)
    {
        await Think();
        if (hand.Count == 0 || _rng.NextDouble() >= 0.35) return null;
        return hand.OrderByDescending(c => c.Boost).ThenBy(_ => _rng.Next()).First();
    }

    /// <summary>Hány lépésre van a legközelebbi ellenséges harcos (szélességi keresés a szomszédsági gráfon).</summary>
    private static int DistanceToEnemy(Space start, Player me)
    {
        var seen = new HashSet<Space> { start };
        var queue = new Queue<(Space Space, int Distance)>();
        queue.Enqueue((start, 0));

        while (queue.Count > 0)
        {
            var (space, distance) = queue.Dequeue();
            if (space.Occupant is { } occupant && occupant.Owner != me && !occupant.IsDefeated)
                return distance;

            foreach (var next in space.Adjacent)
                if (seen.Add(next)) queue.Enqueue((next, distance + 1));
        }
        return int.MaxValue / 2;
    }
}
