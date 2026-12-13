using Unmatched.Input;

namespace Unmatched.Room_Generator;

/// <summary>
/// A játékbeli döntések átvitele a Firebase Realtime Database-en keresztül: rooms/{kód}/moves/{sorszám}.
/// Küldéskor néhányszor újrapróbál; fogadáskor a kért sorszámú döntést kérdezgeti, és időnként ellenőrzi,
/// hogy az ellenfél még a szobában van-e.
/// </summary>
public class RtdbMoveChannel : IMoveChannel
{
    private const int PollIntervalMs = 400;
    private const int PresenceCheckEvery = 15;   // kb. 6 másodpercenként

    private readonly RealtimeDatabaseClient _db;
    private readonly string _roomCode;
    private readonly Func<Task<bool>> _opponentPresent;

    /// <param name="opponentPresent">Megmondja, hogy az ellenfél még a szobában van-e (false esetén OpponentLeftException).</param>
    public RtdbMoveChannel(RealtimeDatabaseClient db, string roomCode, Func<Task<bool>> opponentPresent)
    {
        _db = db;
        _roomCode = roomCode;
        _opponentPresent = opponentPresent;
    }

    public async Task SendAsync(int seq, MoveMessage message)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                await _db.SaveMoveAsync(_roomCode, seq, message);
                return;
            }
            catch (Exception) when (attempt < 4)
            {
                await Task.Delay(500 * attempt);   // átmeneti hálózati hiba: újrapróbáljuk
            }
        }
    }

    public async Task<MoveMessage> ReceiveAsync(int seq, CancellationToken cancellationToken)
    {
        for (int poll = 0; ; poll++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                var message = await _db.GetMoveAsync(_roomCode, seq);
                if (message != null) return message;

                if (poll % PresenceCheckEvery == PresenceCheckEvery - 1 && !await _opponentPresent())
                    throw new OpponentLeftException();
            }
            catch (OpponentLeftException)
            {
                throw;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                // átmeneti hálózati hiba: a következő körben újra megpróbáljuk
            }

            await Task.Delay(PollIntervalMs, cancellationToken);
        }
    }
}
