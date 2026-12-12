using System;

namespace Waila;

internal static class UiExtensions
{
    internal static void SetTextIfChanged(this XUiV_Label label, string text)
    {
        if (label.Text != text)
            label.Text = text;
    }

    internal static XUiController RequiredButton(this XUiController controller, string id)
    {
        XUiController button = controller.GetChildById(id) ?? throw new FormatException($"Missing Waila button '{id}'.");
        // Native SimpleButton templates forward input from their clickable child.
        return button.GetChildById("clickable") ?? throw new FormatException($"Missing Waila button input '{id}'.");
    }

    internal static T RequiredView<T>(this XUiController controller, string id) where T : XUiView =>
        controller.GetChildById(id)?.ViewComponent as T ?? throw new FormatException($"Missing or invalid Waila UI element '{id}'.");
}
