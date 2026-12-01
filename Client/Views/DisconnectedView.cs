using Painter.Drawables;
using Painter.Drawing;

namespace Client.Views;

public class DisconnectedView : Drawable
{
    private readonly Button _reconnectButton;

    public DisconnectedView(Func<Task> onReconnectButtonClick)
    {
        _reconnectButton = new Button
        {
            FocusedColor = Defaults.ButtonFocusedColor,
            UnfocusedColor = Defaults.ButtonUnfocusedColor,
            DisabledColor = Defaults.ButtonDisabledColor,
            Content = new TextBlock
            {
                Text = "Reconnect",
                Alignment = Alignment.Center,
                Y = 1
            }
        };
        
        _reconnectButton.OnClick((_, _) => onReconnectButtonClick.Invoke());
        BuildDrawable();
    }

    public void EnableButtons()
    {
        _reconnectButton.Focusable = true;
    }
    
    public void DisableButtons()
    {
        _reconnectButton.Focusable = false;
    }
    
    private void BuildDrawable()
    {
        var grid = new Grid
            {
                RowDefinitions = RowDefinition.Of($"*, 1, {Defaults.SmallSpacing}, {Defaults.DefaultBlockSize}, *"),
            }
            .SetContent(
                new TextBlock
                {
                    Text = "Guh, looks like you disconnected from the server!",
                    Alignment = Alignment.Center
                }, row: 1)
            .SetContent(
                new Grid { ColumnDefinitions = Defaults.Centered }
                    .SetContent(_reconnectButton, column: 1), row: 3);

        // my grid math is off somewhere in my grid code
        // maybe something to do with the number of fixed size rows i have in the grid above
        // either way
        // adding a static one pixel row to the end of the grid above
        // does not always render that one pixel section, sometimes it gets cut off at the bottom
        // this is a good enough workaround
        var contentGrid = new Grid
            {
                RowDefinitions = RowDefinition.Of("*, 1")
            }
            .SetContent(grid)
            .SetContent(new TextBlock
            {
                Text = "    [TAB]: Cycle Focus  |  [SPACE]: Interact  |  [CTRL+C]: Quit    ",
                OverflowStyle = OverflowStyle.Cutoff,
                BackgroundColor = Color.Black
            }, row: 1);
        
        Attach(contentGrid);
    }
}