using Unmatched.UI.Services;
using Unmatched.UI.Ui;

namespace Unmatched.UI.Screens;

public class CreateRoomScreen : ScreenBase
{
    private const int PollIntervalMs = 1500;

    private readonly IRoomService _rooms;
    private readonly Action _onBack;
    private readonly Action<RoomInfo> _onOpponentJoined;
    private readonly CancellationTokenSource _cts = new();

    private readonly TextBox _nameBox = Theme.Input("Válasz nevet");
    private readonly Button _createButton;
    private readonly Label _codeCaption = Theme.Muted("Szoba kód");
    private readonly Label _codeLabel = Theme.RoomCodeLabel();
    private readonly Button _copyButton;
    private readonly Label _waitingLabel = Theme.Muted("Ellenfél csatlakozásának várása…");
    private readonly ProgressBar _waitingBar = Theme.WaitingBar();
    private readonly Label _status = Theme.Status();
    private readonly Button _backButton;

    private bool _connectionProblem;

    /// <param name="onBack">Called after the room has been deleted.</param>
    /// <param name="onOpponentJoined">Called once a second player is in the room (opens the hero select screen).</param>
    public CreateRoomScreen(IRoomService rooms, Action onBack, Action<RoomInfo> onOpponentJoined)
    {
        SetBackgroundImage(@"Unmatched-Character-Object\card_images\Maps\Unmatched_main_screen.jpg");
        _rooms = rooms;
        _onBack = onBack;
        _onOpponentJoined = onOpponentJoined;

        _createButton = Theme.PrimaryButton("Szoba létrehozása", () => _ = CreateAsync());
        _copyButton = Theme.SecondaryButton("Kód másolása", CopyCode);
        _backButton = Theme.SecondaryButton("Vissza", () => _ = LeaveAsync());

        _nameBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            _ = CreateAsync();
        };

        SetRoomVisible(false);

        Content.Controls.AddRange(new Control[]
        {
            Theme.Heading("Szoba létrehozása"),
            Theme.Muted("Válassz nevet, majd oszd meg a szoba kódot az ellenféllel.", 48),
            _nameBox,
            _createButton,
            _codeCaption,
            _codeLabel,
            _copyButton,
            _waitingLabel,
            _waitingBar,
            _status,
            _backButton
        });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _cts.Cancel();   // stops the polling loop
        base.Dispose(disposing);
    }

    private async Task CreateAsync()
    {
        if (!_createButton.Enabled) return;

        var name = _nameBox.Text.Trim();
        if (name.Length == 0)
        {
            Theme.SetStatus(_status, "Kérlek, adj meg egy nevet.", StatusKind.Error);
            _nameBox.Focus();
            return;
        }

        _nameBox.Enabled = false;
        _createButton.Enabled = false;
        Theme.SetStatus(_status, "Szoba létrehozása…", StatusKind.Info);

        try
        {
            var room = await _rooms.CreateRoomAsync(name);

            // The player left while the room was being created: do not leave an orphan room behind.
            if (IsDisposed)
            {
                await LeaveQuietlyAsync();
                return;
            }

            _codeLabel.Text = room.Code;
            Theme.SetStatus(_status, "", StatusKind.Info);
            SetRoomVisible(true);

            _ = WaitForOpponentAsync(room);
        }
        catch (Exception ex)
        {
            if (IsDisposed) return;

            Theme.SetStatus(_status, $"Nem sikerült létrehozni a szobát: {ex.Message}", StatusKind.Error);
            _nameBox.Enabled = true;
            _createButton.Enabled = true;
        }
    }

    /// <summary>Polls the room until a second player appears, then moves on to hero selection.</summary>
    private async Task WaitForOpponentAsync(RoomInfo room)
    {
        try
        {
            while (true)
            {
                await Task.Delay(PollIntervalMs, _cts.Token);

                try
                {
                    var state = await _rooms.GetRoomStateAsync(room.Code);
                    if (IsDisposed || _cts.IsCancellationRequested) return;

                    if (state == null)
                    {
                        Theme.SetStatus(_status, "A szoba nem létezik.", StatusKind.Error);
                        return;
                    }

                    if (state.Players.Count >= 2)
                    {
                        _onOpponentJoined(room);
                        return;
                    }

                    if (_connectionProblem)
                    {
                        _connectionProblem = false;
                        Theme.SetStatus(_status, "", StatusKind.Info);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    if (IsDisposed) return;
                    _connectionProblem = true;
                    Theme.SetStatus(_status, "Kapcsolódási probléma, újrapróbálkozás…", StatusKind.Error);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // screen closed
        }
    }

    /// <summary>Deletes the room (we are the host) and goes back.</summary>
    private async Task LeaveAsync()
    {
        _backButton.Enabled = false;
        _cts.Cancel();
        await LeaveQuietlyAsync();
        if (!IsDisposed) _onBack();
    }

    private async Task LeaveQuietlyAsync()
    {
        try { await _rooms.LeaveRoomAsync(); }
        catch (Exception) { /* best effort: if we are offline the room stays in the database */ }
    }

    private void SetRoomVisible(bool created)
    {
        _nameBox.Visible = !created;
        _createButton.Visible = !created;

        _codeCaption.Visible = created;
        _codeLabel.Visible = created;
        _copyButton.Visible = created;
        _waitingLabel.Visible = created;
        _waitingBar.Visible = created;

        _backButton.Text = created ? "Szoba elhagyása" : "Vissza";
    }

    private void CopyCode()
    {
        try
        {
            Clipboard.SetText(_codeLabel.Text);
            Theme.SetStatus(_status, "Kód másolva a vágólapra.", StatusKind.Success);
        }
        catch (Exception)
        {
            Theme.SetStatus(_status, "Nem sikerült hozzáférni a vágólapra.", StatusKind.Error);
        }
    }
}