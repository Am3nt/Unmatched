using Unmatched.UI.Services;
using Unmatched.UI.Ui;

namespace Unmatched.UI.Screens;

public class JoinRoomScreen : ScreenBase
{
    private readonly IRoomService _rooms;
    private readonly Action<RoomInfo> _onJoined;

    private readonly TextBox _nameBox = Theme.Input("Your name");
    private readonly TextBox _codeBox = Theme.Input("Room code", RoomCode.Length);
    private readonly Button _joinButton;
    private readonly Label _status = Theme.Status();

    /// <param name="onJoined">Called once we are in the room (both players are present, so hero select can open).</param>
    public JoinRoomScreen(IRoomService rooms, Action onBack, Action<RoomInfo> onJoined)
    {
        _rooms = rooms;
        _onJoined = onJoined;

        _codeBox.CharacterCasing = CharacterCasing.Upper;
        _joinButton = Theme.PrimaryButton("Join", () => _ = JoinAsync());

        void EnterToJoin(object? sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            _ = JoinAsync();
        }
        _nameBox.KeyDown += EnterToJoin;
        _codeBox.KeyDown += EnterToJoin;

        Content.Controls.AddRange(new Control[]
        {
            Theme.Heading("Join a room"),
            Theme.Muted("Enter your name and the room code your opponent shared.", 48),
            _nameBox,
            _codeBox,
            _joinButton,
            _status,
            Theme.SecondaryButton("Back", onBack)
        });
    }

    private async Task JoinAsync()
    {
        if (!_joinButton.Enabled) return;

        var name = _nameBox.Text.Trim();
        var code = _codeBox.Text.Trim().ToUpperInvariant();

        if (name.Length == 0)
        {
            Theme.SetStatus(_status, "Please enter your name.", StatusKind.Error);
            _nameBox.Focus();
            return;
        }

        if (!RoomCode.IsValid(code))
        {
            Theme.SetStatus(_status, $"Room codes are {RoomCode.Length} characters (letters and digits).", StatusKind.Error);
            _codeBox.Focus();
            return;
        }

        SetInputsEnabled(false);
        Theme.SetStatus(_status, "Joining room…", StatusKind.Info);

        try
        {
            var room = await _rooms.JoinRoomAsync(code, name);

            // The player pressed Back while joining: undo the join so the room is not left full.
            if (IsDisposed)
            {
                try { await _rooms.LeaveRoomAsync(); } catch (Exception) { }
                return;
            }

            Theme.SetStatus(_status, $"Joined room {room.Code}.", StatusKind.Success);
            _onJoined(room);
        }
        catch (Exception ex)
        {
            if (IsDisposed) return;

            Theme.SetStatus(_status, $"Could not join: {ex.Message}", StatusKind.Error);
            SetInputsEnabled(true);
        }
    }

    private void SetInputsEnabled(bool enabled)
    {
        _nameBox.Enabled = enabled;
        _codeBox.Enabled = enabled;
        _joinButton.Enabled = enabled;
    }
}