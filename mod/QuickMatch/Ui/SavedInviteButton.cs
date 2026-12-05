using Godot;
using QuickMatch.Localization;
using QuickMatch.Matchmaking;

namespace QuickMatch.Ui;

internal static class SavedInviteButton
{
    private const string NodeName = "QuickMatchSavedInvite";

    public static void Add(Control screen, ulong lobby, ulong host)
    {
        if (!GodotObject.IsInstanceValid(screen))
        {
            return;
        }
        if (screen.GetNodeOrNull<Node>(NodeName) is { } existing)
        {
            screen.RemoveChild(existing);
            existing.QueueFree();
        }
        var button = GameLook.Button(NodeName, Loc.Get("QUICKMATCH.LINK.copy"), () =>
        {
            DisplayServer.ClipboardSet(LinkPolicy.InviteLink(lobby, host));
            Notice.Show(Loc.Get("QUICKMATCH.LINK.copied"), 2);
        });
        screen.AddChild(button);
        button.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight);
        button.OffsetRight = -40;
        button.OffsetLeft = button.OffsetRight - button.CustomMinimumSize.X;
        button.OffsetTop = 40;
        button.OffsetBottom = button.OffsetTop + button.CustomMinimumSize.Y;

        void Unsubscribe()
        {
            if (GodotObject.IsInstanceValid(screen))
            {
                screen.VisibilityChanged -= RemoveWhenClosed;
            }
        }

        void RemoveWhenClosed()
        {
            if (!GodotObject.IsInstanceValid(screen) || !GodotObject.IsInstanceValid(button))
            {
                Unsubscribe();
                return;
            }
            if (!screen.Visible)
            {
                Unsubscribe();
                button.QueueFree();
            }
        }

        screen.VisibilityChanged += RemoveWhenClosed;
        button.TreeExiting += Unsubscribe;
    }
}
