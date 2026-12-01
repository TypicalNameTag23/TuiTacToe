using Painter.Events;

namespace Client.Drawables;

public class NumericalTextBox : LimitedTextBox
{
    public override void Interact(KeyPressedEventArgs args)
    {
        // allow special characters such as delete to be passed on (127, 0-31)
        // disallow all other characters besides numbers (48-57)
        if (args.Character > 31 && args.Character < 127 && (Text.Length >= CharacterLimit || args.Character < 48 || args.Character > 57))
        {
            args.Handled = true;
            return;
        }

        base.Interact(args);
    }
}