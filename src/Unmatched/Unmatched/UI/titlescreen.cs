using Unmatched.UI.Ui;

namespace Unmatched.UI.Screens;

public class TitleScreen : ScreenBase
{
    public TitleScreen(Action onCreateRoom, Action onJoinRoom, Action onQuit)
    {
        SetBackgroundImage(@"Unmatched-Character-Object\card_images\Maps\Unmatched_main_screen.jpg");
        Content.Controls.Add(Theme.Title("UNMATCHED"));
        Content.Controls.Add(Theme.Spacer(20));
        Content.Controls.Add(Theme.PrimaryButton("Szoba létrehozása", onCreateRoom));
        Content.Controls.Add(Theme.SecondaryButton("Csatlakozás szobához", onJoinRoom));
        Content.Controls.Add(Theme.SecondaryButton("Kilépés", onQuit));
    }
}