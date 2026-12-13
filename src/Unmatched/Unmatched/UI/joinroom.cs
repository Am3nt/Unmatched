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
        SetBackgroundImage(@"Unmatched-Character-Object\card_images\Maps\Unmatched_main_screen.jpg");
        _rooms = rooms;
        _onJoined = onJoined;

        _codeBox.CharacterCasing = CharacterCasing.Upper;
        _joinButton = Theme.PrimaryButton("Csatlakozás", () => _ = JoinAsync());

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
            Theme.Heading("Csatlakozás szobához"),
            Theme.Muted("Add meg a neved és a szobakódot, amit az ellenfél megosztott.", 48),
            _nameBox,
            _codeBox,
            _joinButton,
            _status,
            Theme.SecondaryButton("Vissza", onBack)
        });
    }

    private async Task JoinAsync()
    {
        if (!_joinButton.Enabled) return;

        var name = _nameBox.Text.Trim();
        var code = _codeBox.Text.Trim().ToUpperInvariant();

        if (name.Length == 0)
        {
            Theme.SetStatus(_status, "Kérlek add meg a neved.", StatusKind.Error);
            _nameBox.Focus();
            return;
        }

        if (!RoomCode.IsValid(code))
        {
            Theme.SetStatus(_status, $"A szobakód {RoomCode.Length} karakteres (betűk és számok).", StatusKind.Error);
            _codeBox.Focus();
            return;
        }

        SetInputsEnabled(false);
        Theme.SetStatus(_status, "Csatlakozás a szobához…", StatusKind.Info);

        try
        {
            var room = await _rooms.JoinRoomAsync(code, name);

            // The player pressed Back while joining: undo the join so the room is not left full.
            if (IsDisposed)
            {
                try { await _rooms.LeaveRoomAsync(); } catch (Exception) { }
                return;
            }

            Theme.SetStatus(_status, $"Csatlakozva a(z) {room.Code} szobához.", StatusKind.Success);
            _onJoined(room);
        }
        catch (Exception ex)
        {
            if (IsDisposed) return;

            Theme.SetStatus(_status, $"Sikertelen csatlakozás: {ex.Message}", StatusKind.Error);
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