using Unmatched.Core.Actions;
using Unmatched.Core.Board;
using Unmatched.Core.Cards;
using Unmatched.Core.Fighters;
using Unmatched.Core.Game;
using Unmatched.Core.Players;

namespace Unmatched.UI.Ui;

/// <summary>
/// Az IPlayerInput felületes megvalósítása: a játékmotor kérdéseire az ember a pályára, a kézre és a gombokra
/// kattintva válaszol. Minden kérdésnél csak a legális lehetőségek kattinthatók (kiemelt mezők, kiemelt lapok,
/// a kérdés melletti gombok). A válaszra a motor aszinkron módon vár.
///
/// Egyszerre egy kérdés lehet függőben (egy emberi játékos); a gép ellenfél kérdéseit a PlayerInputRouter
/// a BotPlayerInput felé irányítja.
/// </summary>
public class UiPlayerInput : IPlayerInput
{
    private readonly BoardView _board;
    private readonly HandView _hand;
    private readonly PromptBar _prompt;
    private readonly Action _refresh;

    private Action<Space>? _onSpace;
    private Action<Card>? _onCard;
    private Action? _cancelPending;
    private bool _cancelled;

    /// <param name="refresh">A felület frissítése (kéz, számlálók): minden kérdés előtt lefut, hogy a játékos a mai állapotot lássa.</param>
    public UiPlayerInput(BoardView board, HandView hand, PromptBar prompt, Action refresh)
    {
        _board = board;
        _hand = hand;
        _prompt = prompt;
        _refresh = refresh;

        _board.SpaceClicked += space => _onSpace?.Invoke(space);
        _hand.CardClicked += card => _onCard?.Invoke(card);
    }

    /// <summary>Leállítja a függő kérdést (a motor OperationCanceledException-t kap), és újabbat sem fogad el.</summary>
    public void Cancel()
    {
        _cancelled = true;
        var pending = _cancelPending;
        ClearRequest();
        pending?.Invoke();
    }

    // ---------- a motor kérdései ----------

    public Task<IGameAction> ChooseActionAsync(Player player, IReadOnlyList<IGameAction> legal) =>
        Request<IGameAction>(tcs =>
            _prompt.Show($"{player.Name}: válassz akciót",
                legal.Select(a => (a.Name, (Action)(() => Done(tcs, a)))).ToArray()));

    public Task<Fighter> ChooseFighterAsync(Player player, IReadOnlyList<Fighter> options, string prompt) =>
        Request<Fighter>(tcs =>
        {
            _board.SetHighlights(options.Where(f => f.Space != null).Select(f => f.Space!), HighlightKind.Selected);
            _prompt.Show($"{player.Name}: {prompt} (kattints a sárga mezők egyikére)");
            _onSpace = space =>
            {
                if (space.Occupant is Fighter fighter && options.Contains(fighter)) Done(tcs, fighter);
            };
        });

    public Task<Fighter> ChooseTargetAsync(Player player, Fighter attacker, IReadOnlyList<Fighter> targets) =>
        Request<Fighter>(tcs =>
        {
            _board.SetHighlights(targets.Where(f => f.Space != null).Select(f => f.Space!), HighlightKind.Target);
            _prompt.Show($"{player.Name}: ki a célpont? ({attacker.Name} támad, kattints egy piros mezőre)");
            _onSpace = space =>
            {
                if (space.Occupant is Fighter target && targets.Contains(target)) Done(tcs, target);
            };
        });

    public Task<Space?> ChooseSpaceAsync(Player player, Fighter fighter, IReadOnlyList<Space> options) =>
        Request<Space?>(tcs =>
        {
            _board.SetHighlights(options, HighlightKind.Reachable);
            _prompt.Show($"{player.Name}: hová lép {fighter.Name}? (zöld mezők)",
                ("Marad", () => Done<Space?>(tcs, null)));
            _onSpace = space => Done<Space?>(tcs, space);
        });

    public Task<Space?> ChooseTargetSpaceAsync(Player player, string prompt, IReadOnlyList<Space> options, bool optional) =>
        Request<Space?>(tcs =>
        {
            _board.SetHighlights(options, HighlightKind.Reachable);
            if (optional)
                _prompt.Show($"{player.Name}: {prompt} (zöld mezők)", ("Kihagyom", () => Done<Space?>(tcs, null)));
            else
                _prompt.Show($"{player.Name}: {prompt} (zöld mezők)");
            _onSpace = space => Done<Space?>(tcs, space);
        });

    public Task<Card> ChooseAttackCardAsync(Player player, Fighter attacker, Fighter defender, IReadOnlyList<Card> legal) =>
        Request<Card>(tcs =>
        {
            _hand.SetSelectable(legal);
            _prompt.Show($"{player.Name}: válaszd ki a támadó lapot ({attacker.Name} → {defender.Name})");
            _onCard = card => Done(tcs, card);
        });

    public Task<Card?> ChooseDefenseCardAsync(Player player, Fighter defender, Fighter attacker, IReadOnlyList<Card> legal) =>
        Request<Card?>(tcs =>
        {
            _hand.SetSelectable(legal);
            _prompt.Show($"{player.Name}: védő lap? ({attacker.Name} támadja {defender.Name}-t)",
                ("Nem védek", () => Done<Card?>(tcs, null)));
            _onCard = card => Done<Card?>(tcs, card);
        });

    public Task<Card> ChooseCardAsync(Player player, IReadOnlyList<Card> options, string prompt)
    {
        // Ha a lapok nincsenek a kézben (pl. a pakli felső lapjai), felugró ablak mutatja őket.
        if (!options.All(card => player.Hand.Contains(card)))
        {
            if (_cancelled) return Task.FromCanceled<Card>(new CancellationToken(true));

            _refresh();
            return Task.FromResult(CardPickerForm.Pick(_board.FindForm(), $"{player.Name}: {prompt}", options));
        }

        return Request<Card>(tcs =>
        {
            _hand.SetSelectable(options);
            _prompt.Show($"{player.Name}: {prompt}");
            _onCard = card => Done(tcs, card);
        });
    }

    public Task<Card?> ChooseBoostCardAsync(Player player, IReadOnlyList<Card> hand) =>
        Request<Card?>(tcs =>
        {
            _hand.SetSelectable(hand);
            _prompt.Show($"{player.Name}: eldobsz egy lapot a boosthoz? (a lap boost értéke hozzáadódik)",
                ("Nem boostolok", () => Done<Card?>(tcs, null)));
            _onCard = card => Done<Card?>(tcs, card);
        });

    // ---------- közös ----------

    private Task<T> Request<T>(Action<TaskCompletionSource<T>> show)
    {
        if (_cancelled) return Task.FromCanceled<T>(new CancellationToken(true));

        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _cancelPending = () => tcs.TrySetCanceled();

        _refresh();
        show(tcs);
        return tcs.Task;
    }

    private void Done<T>(TaskCompletionSource<T> tcs, T value)
    {
        ClearRequest();
        tcs.TrySetResult(value);
    }

    /// <summary>A kérdés lezárása: a kiemelések, a kattintható lapok és a gombok eltűnnek.</summary>
    private void ClearRequest()
    {
        _onSpace = null;
        _onCard = null;
        _cancelPending = null;
        _board.ClearHighlights();
        _hand.SetSelectable(null);
        _prompt.Idle();
    }
}
