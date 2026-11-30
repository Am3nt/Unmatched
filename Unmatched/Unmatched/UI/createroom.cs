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

    private readonly TextBox _nameBox = Theme.Input("Your name");
    private readonly Button _createButton;
    private readonly Label _codeCaption = Theme.Muted("Room code");
    private readonly Label _codeLabel = Theme.RoomCodeLabel();
    private readonly Button _copyButton;
    private readonly Label _waitingLabel = Theme.Muted("Waiting for an opponent to join…");
    private readonly ProgressBar _waitingBar = Theme.WaitingBar();
    private readonly Label _status = Theme.Status();
    private readonly Button _backButton;

    private bool _connectionProblem;

    /// <param name="onBack">Called after the room has been deleted.</param>
    /// <param name="onOpponentJoined">Called once a second player is in the room (opens the hero select screen).</param>
    public CreateRoomScreen(IRoomService rooms, Action onBack, Action<RoomInfo> onOpponentJoined)
    {
        _rooms = rooms;
        _onBack = onBack;
        _onOpponentJoined = onOpponentJoined;

        _createButton = Theme.PrimaryButton("Create", () => _ = CreateAsync());
        _copyButton = Theme.SecondaryButton("Copy code", CopyCode);
        _backButton = Theme.SecondaryButton("Back", () => _ = LeaveAsync());

        _nameBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            _ = CreateAsync();
        };

        SetRoomVisible(false);

        Content.Controls.AddRange(new Control[]
        {
            Theme.Heading("Create a room"),
            Theme.Muted("Choose a name, then share the room code with your opponent.", 48),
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
            Theme.SetStatus(_status, "Please enter your name.", StatusKind.Error);
            _nameBox.Focus();
            return;
        }

        _nameBox.Enabled = false;
        _createButton.Enabled = false;
        Theme.SetStatus(_status, "Creating room…", StatusKind.Info);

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

            Theme.SetStatus(_status, $"Could not create room: {ex.Message}", StatusKind.Error);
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
                        Theme.SetStatus(_status, "The room no longer exists.", StatusKind.Error);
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
                    Theme.SetStatus(_status, "Connection problem, retrying…", StatusKind.Error);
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

        _backButton.Text = created ? "Leave room" : "Back";
    }

    private void CopyCode()
    {
        try
        {
            Clipboard.SetText(_codeLabel.Text);
            Theme.SetStatus(_status, "Code copied to clipboard.", StatusKind.Success);
        }
        catch (Exception)
        {
            Theme.SetStatus(_status, "Could not access the clipboard.", StatusKind.Error);
        }
    }
}