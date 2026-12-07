using Unmatched.Core.Cards;
using Unmatched.Core.Fighters;
using Unmatched.Core.Game;
using Unmatched.Core.Players;

namespace Unmatched.Core.Actions;

public class SchemeAction : IGameAction
{
    public ActionType Type => ActionType.Scheme;
    public string Name => "Séma";
    public override string ToString() => Name;

    private static List<Card> SchemeCards(Player p) => p.Hand.Where(c => c.Type == CardType.Scheme).ToList();

    /// <summary>Csak azok a sémák játszhatók ki, amelyeket valamelyik élő harcos (hős vagy sidekick) kijátszhat.</summary>
    private static List<Card> PlayableSchemes(Player p) =>
        SchemeCards(p).Where(c => p.AliveFighters.Any(f => c.CanBePlayedBy(f))).ToList();

    public bool CanExecute(GameState state, Player player) => PlayableSchemes(player).Count > 0;

    public async Task ExecuteAsync(GameState state, Player player, IPlayerInput input)
    {
        var options = PlayableSchemes(player);
        if (options.Count == 0) throw new InvalidOperationException("Nincs kijátszható séma lapod.");

        var card = await input.ChooseCardAsync(player, options, "Melyik sémát játszod ki?");
        if (!options.Contains(card)) throw new InvalidOperationException("Érvénytelen séma lap.");

        // A séma "tulajdonosa" az a harcos, aki kijátssza: Merlin lapját Merlin, Arthurét Arthur, az "ANY" lapot bármelyik.
        var users = player.AliveFighters.Where(f => card.CanBePlayedBy(f)).ToList();
        var user = users.Count == 1
            ? users[0]
            : await input.ChooseFighterAsync(player, users, "Melyik harcos játssza ki a sémát?");
        if (!users.Contains(user)) throw new InvalidOperationException("Érvénytelen harcos.");

        player.Hand.Remove(card);
        state.Log($"{player.Name} kijátssza: {card.Name} ({user.Name}).");



        foreach (var effect in card.SchemeEffects)
            await effect.ApplyAsync(state, user, input);

        player.DiscardPile.Add(card);
    }
}