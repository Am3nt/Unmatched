using Unmatched.Core.Actions;
using Unmatched.Core.Board;
using Unmatched.Core.Cards;
using Unmatched.Core.Fighters;
using Unmatched.Core.Game;
using Unmatched.Core.Players;

namespace Unmatched.Input;

/// <summary>
/// A motor minden kérdésében szerepel, hogy melyik játékostól kérdez. Ez az osztály a kérdést az adott játékos
/// bemenetére irányítja: az ember a felületen válaszol (UiPlayerInput), a gép magától (BotPlayerInput),
/// később a távoli játékos a hálózaton keresztül (RemotePlayerInput).
/// </summary>
public class PlayerInputRouter : IPlayerInput
{
    private readonly Dictionary<Player, IPlayerInput> _inputs = new();

    public void Assign(Player player, IPlayerInput input) => _inputs[player] = input;

    private IPlayerInput For(Player player) =>
        _inputs.TryGetValue(player, out var input)
            ? input
            : throw new InvalidOperationException($"{player.Name} játékoshoz nincs bemenet rendelve.");

    public Task<IGameAction> ChooseActionAsync(Player player, IReadOnlyList<IGameAction> legal) =>
        For(player).ChooseActionAsync(player, legal);

    public Task<Fighter> ChooseFighterAsync(Player player, IReadOnlyList<Fighter> options, string prompt) =>
        For(player).ChooseFighterAsync(player, options, prompt);

    public Task<Fighter> ChooseTargetAsync(Player player, Fighter attacker, IReadOnlyList<Fighter> targets) =>
        For(player).ChooseTargetAsync(player, attacker, targets);

    public Task<Space?> ChooseSpaceAsync(Player player, Fighter fighter, IReadOnlyList<Space> options) =>
        For(player).ChooseSpaceAsync(player, fighter, options);

    public Task<Space?> ChooseTargetSpaceAsync(Player player, string prompt, IReadOnlyList<Space> options, bool optional) =>
        For(player).ChooseTargetSpaceAsync(player, prompt, options, optional);

    public Task<Card> ChooseAttackCardAsync(Player player, Fighter attacker, Fighter defender, IReadOnlyList<Card> legal) =>
        For(player).ChooseAttackCardAsync(player, attacker, defender, legal);

    public Task<Card?> ChooseDefenseCardAsync(Player player, Fighter defender, Fighter attacker, IReadOnlyList<Card> legal) =>
        For(player).ChooseDefenseCardAsync(player, defender, attacker, legal);

    public Task<Card> ChooseCardAsync(Player player, IReadOnlyList<Card> options, string prompt) =>
        For(player).ChooseCardAsync(player, options, prompt);

    public Task<Card?> ChooseBoostCardAsync(Player player, IReadOnlyList<Card> hand) =>
        For(player).ChooseBoostCardAsync(player, hand);
}
