using Unmatched.UI.Screens;
using Unmatched.UI.Services;
using Unmatched.UI.Ui;

namespace Unmatched.UI;

/// <summary>The one window. It just swaps which screen is shown.</summary>
public class MainForm : Form
{
    private readonly IRoomService _rooms;
    private bool _closing;

    public MainForm() : this(new RealtimeRoomService()) { }

    public MainForm(IRoomService rooms)
    {
        _rooms = rooms;

        Text = "Unmatched";
        ClientSize = new Size(960, 640);
        MinimumSize = new Size(640, 520);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.Background;

        KeyPreview = true;
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.F10) GoTo(BuildPractice);
        };

        KeyPreview = true;
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.F10) GoTo(BuildPractice);
        };

        SetScreen(BuildTitle());

    }

    private ScreenBase BuildPractice() =>
    new GameScreen(new GameParticipants("Te", "Arthur", "Gép", "Medusa", Environment.TickCount.ToString()),
                   onLeave: () => GoTo(BuildTitle));

    private void GoTo(Func<ScreenBase> build) => BeginInvoke(new Action(() => SetScreen(build())));

    private ScreenBase BuildTitle() =>
        new TitleScreen(
            onCreateRoom: () => GoTo(BuildCreateRoom),
            onJoinRoom: () => GoTo(BuildJoinRoom),
            onQuit: Close);

    private ScreenBase BuildCreateRoom() =>
        new CreateRoomScreen(_rooms,
            onBack: () => GoTo(BuildTitle),
            onOpponentJoined: room => GoTo(() => BuildHeroSelect(room)));

    private ScreenBase BuildJoinRoom() =>
        new JoinRoomScreen(_rooms,
            onBack: () => GoTo(BuildTitle),
            onJoined: room => GoTo(() => BuildHeroSelect(room)));

    private ScreenBase BuildHeroSelect(RoomInfo room) =>
        new HeroSelectScreen(_rooms, room,
            onLeave: () => GoTo(BuildTitle),
            onRoomClosed: OnRoomClosedByHost,
            onBothReady: state => GoTo(() => BuildGame(room, state)));

    // Akkor nyílik meg, ha mindkét játékos választott hőst.
    private ScreenBase BuildGame(RoomInfo room, RoomState state) =>
        new GameScreen(_rooms, room, state,
            onLeave: () => GoTo(BuildTitle),
            onRoomClosed: OnRoomClosedByHost);

    private void OnRoomClosedByHost()
    {
        MessageBox.Show(this, "A szoba lezárva lett a host által.", "Unmatched",
            MessageBoxButtons.OK, MessageBoxIcon.Information);
        GoTo(BuildTitle);
    }


    private void SetScreen(ScreenBase screen)
    {
        SuspendLayout();
        foreach (var old in Controls.Cast<Control>().ToList())
        {
            Controls.Remove(old);
            old.Dispose();
        }
        Controls.Add(screen);
        ResumeLayout();
    }

    // Closing the window while in a room: the host's room is deleted (the guest just leaves), then the window really closes.
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (e.Cancel || _closing || _rooms.CurrentRoom == null) return;

        e.Cancel = true;
        _closing = true;
        _ = LeaveAndCloseAsync();
    }

    private async Task LeaveAndCloseAsync()
    {
        try { await _rooms.LeaveRoomAsync().WaitAsync(TimeSpan.FromSeconds(3)); }
        catch (Exception) { /* best effort: do not block closing the window */ }
        Close();
    }
} 