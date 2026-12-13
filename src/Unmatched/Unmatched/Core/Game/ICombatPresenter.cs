using Unmatched.Core.Battles;

namespace Unmatched.Core.Game;

/// <summary>
/// A felület ezen keresztül mutatja meg a harcot. A játékmotor nem függ a megjelenítéstől: ha nincs presenter, a harc
/// a megszokott módon, szünet nélkül zajlik. A presenter csak megjelenít és vár, a játék állapotát nem változtatja,
/// ezért két gépen különböző időzítés mellett is ugyanaz történik.
/// </summary>
public interface ICombatPresenter
{
    /// <summary>A két lap felfordult (a támadó és a védő lapja, a lapok alap értékével). A Task akkor ér véget, ha tovább lehet lépni.</summary>
    Task RevealAsync(Combat combat);

    /// <summary>A harci értékek véglegesek, a sebzés megtörtént (az "AFTER COMBAT" hatások előtt).</summary>
    Task DamageAsync(Combat combat);
}
