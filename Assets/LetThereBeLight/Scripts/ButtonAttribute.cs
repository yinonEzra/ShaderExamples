using System;

public class ButtonAttribute : Attribute
{
    public string ButtonText { get; }

    public ButtonAttribute(string buttonText = null)
    {
        ButtonText = buttonText;
    }

}
