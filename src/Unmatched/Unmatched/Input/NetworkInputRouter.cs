using Unmatched.Core.Actions;
using Unmatched.Core.Board;
using Unmatched.Core.Cards;
using Unmatched.Core.Fighters;
using Unmatched.Core.Game;
using Unmatched.Core.Players;

namespace Unmatched.Input;

/// <summary>Egy játékbeli döntés a hálózaton. A Kind a kérdés fajtája, a Value a választás kódolt alakja.</summary>
public record MoveMessage(string Kind, string Value);

/// <summary>A döntések átvitele a két gép között. A sorszám (seq) a kérdés sorszáma a játékban: mindkét gép ugyanúgy számolja.</summary>
public interface IMoveChannel
{
    Task SendAsync(int seq, MoveMessage message);

    /// <summary>Megvárja a megadott sorszámú döntést. OpponentLeftException-t dob, ha az ellenfél kilépett.</summary>
    Task<MoveMessage> ReceiveAsync(int seq, CancellationToken cancellationToken);
}

public class OpponentLeftException : Exception
{
    public OpponentLeftException() : base("Az ellenfél kilépett a játékból.") { }
}

/// <summary>
/// Hálózati játék "lockstep" módban: mindkét gép lefuttatja a teljes játékmotort ugyanabból a kezdőállapotból, és csak
/// a játékosok döntéseit küldik át egymásnak. A motor determinisztikus (közös mag, azonos kezdőállapot), ezért ugyanazokból a
/// döntésekből mindkét gépen ugyanaz a játék lesz.
///
/// A motor minden kérdésére (Choose...) ez az osztály válaszol: a saját játékos kérdését a felületen az ember
/// (localInput) dönti el, a döntést elküldjük; az ellenfél kérdésére a hálózatról várjuk a döntést.
/// A kérdések sorszáma (seq) azonos a két gépen, ezért a döntések párosítása egyértelmű.
///
/// A döntések kódolása: lista-elemnél az index (-1 = nincs), mezőnél a mező azonosítója (-1 = nincs). A listák sorrendje
/// mindkét gépen ugyanaz, ezért az index egyértelmű.
/// </summary>
public class NetworkInputRouter : IPlayerInput
{
    private readonly Player _local;
    private readonly Player _remote;
    private readonly IPlayerInput _localInput;
    private readonly IMoveChannel _channel;
    private readonly CancellationToken _cancellationToken;
    private int _seq;

    /// <summary>igaz, amíg az ellenfél döntésére várunk (a felület kiírhatja: "Az ellenfél gondolkodik…").</summary>
    public event Action<bool>? WaitingForOpponent;

    public NetworkInputRouter(Player local, IPlayerInput localInput, Player remote, IMoveChannel channel,
                              CancellationToken cancellationToken = default)
    {
        _local = local;
        _localInput = localInput;
        _remote = remote;
        _channel = channel;
        _cancellationToken = cancellationToken;
    }

    // ---------- közös ----------

    /// <summary>
    /// Fontos: a sorszámot (seq) az első await előtt, szinkron módon osztjuk ki, így a motor hívási sorrendje határozza meg,
    /// és mindkét gépen ugyanaz lesz (pl. a támadó és a védő lapjának kérdése egymás után, egyszerre indul).
    /// </summary>
    private async Task<T> RunAsync<T>(Player player, string kind, Func<Task<T>> ask, Func<T, string> encode, Func<string, T> decode)
    {
        int seq = _seq++;

        if (player == _local)
        {
            var result = await ask();
            await _channel.SendAsync(seq, new MoveMessage(kind, encode(result)));
            return result;
        }

        if (player != _remote)
            throw new InvalidOperationException($"{player.Name} játékos sem a helyi, sem a távoli játékos.");

        WaitingForOpponent?.Invoke(true);
        try
        {
            var message = await _channel.ReceiveAsync(seq, _cancellationToken);
            if (message.Kind != kind)
                throw new InvalidOperationException(
                    $"Szinkronhiba: a(z) {seq}. döntés fajtája '{message.Kind}', a várt '{kind}'.");
            return decode(message.Value);
        }
        finally
        {
            WaitingForOpponent?.Invoke(false);
        }
    }

    // lista-elem <-> szöveg (index, -1 = nincs)
    private static string EncodeItem<T>(IReadOnlyList<T> list, T? item) where T : class
    {
        if (item == null) return "-1";
        for (int i = 0; i < list.Count; i++)
            if (ReferenceEquals(list[i], item)) return i.ToString();
        throw new InvalidOperationException("A választott elem nincs a lehetőségek között.");
    }

    private static T? DecodeItem<T>(IReadOnlyList<T> list, string value) where T : class
    {
        int index = int.Parse(value);
        if (index == -1) return null;
        if (index < 0 || index >= list.Count)
            throw new InvalidOperationException($"Szinkronhiba: érvénytelen index ({index}), lehetőségek: {list.Count}.");
        return list[index];
    }

    private static T DecodeRequired<T>(IReadOnlyList<T> list, string value) where T : class =>
        DecodeItem(list, value) ?? throw new InvalidOperationException("Szinkronhiba: hiányzó kötelező döntés.");

    // mező <-> szöveg (azonosító, -1 = nincs)
    private static string EncodeSpace(Space? space) => space == null ? "-1" : space.Id.ToString();

    private static Space? DecodeSpace(IReadOnlyList<Space> options, string value)
    {
        int id = int.Parse(value);
        if (id == -1) return null;
        return options.FirstOrDefault(s => s.Id == id)
               ?? throw new InvalidOperationException($"Szinkronhiba: a(z) {id} azonosítójú mező nincs a lehetőségek között.");
    }

    // ---------- a motor kérdései ----------

    public Task<IGameAction> ChooseActionAsync(Player player, IReadOnlyList<IGameAction> legal) =>
        RunAsync(player, "action",
            () => _localInput.ChooseActionAsync(player, legal),
            a => EncodeItem(legal, a),
            v => DecodeRequired(legal, v));

    public Task<Fighter> ChooseFighterAsync(Player player, IReadOnlyList<Fighter> options, string prompt) =>
        RunAsync(player, "fighter",
            () => _localInput.ChooseFighterAsync(player, options, prompt),
            f => EncodeItem(options, f),
            v => DecodeRequired(options, v));

    public Task<Fighter> ChooseTargetAsync(Player player, Fighter attacker, IReadOnlyList<Fighter> targets) =>
        RunAsync(player, "target",
            () => _localInput.ChooseTargetAsync(player, attacker, targets),
            f => EncodeItem(targets, f),
            v => DecodeRequired(targets, v));

    public Task<Space?> ChooseSpaceAsync(Player player, Fighter fighter, IReadOnlyList<Space> options) =>
        RunAsync<Space?>(player, "space",
            () => _localInput.ChooseSpaceAsync(player, fighter, options),
            EncodeSpace,
            v => DecodeSpace(options, v));

    public Task<Space?> ChooseTargetSpaceAsync(Player player, string prompt, IReadOnlyList<Space> options, bool optional) =>
        RunAsync<Space?>(player, "targetspace",
            () => _localInput.ChooseTargetSpaceAsync(player, prompt, options, optional),
            EncodeSpace,
            v => DecodeSpace(options, v));

    public Task<Card> ChooseAttackCardAsync(Player player, Fighter attacker, Fighter defender, IReadOnlyList<Card> legal) =>
        RunAsync(player, "attackcard",
            () => _localInput.ChooseAttackCardAsync(player, attacker, defender, legal),
            c => EncodeItem(legal, c),
            v => DecodeRequired(legal, v));

    public Task<Card?> ChooseDefenseCardAsync(Player player, Fighter defender, Fighter attacker, IReadOnlyList<Card> legal) =>
        RunAsync<Card?>(player, "defensecard",
            () => _localInput.ChooseDefenseCardAsync(player, defender, attacker, legal),
            c => EncodeItem(legal, c),
            v => DecodeItem(legal, v));

    public Task<Card> ChooseCardAsync(Player player, IReadOnlyList<Card> options, string prompt) =>
        RunAsync(player, "card",
            () => _localInput.ChooseCardAsync(player, options, prompt),
            c => EncodeItem(options, c),
            v => DecodeRequired(options, v));

    public Task<Card?> ChooseBoostCardAsync(Player player, IReadOnlyList<Card> hand) =>
        RunAsync<Card?>(player, "boost",
            () => _localInput.ChooseBoostCardAsync(player, hand),
            c => EncodeItem(hand, c),
            v => DecodeItem(hand, v));
}
