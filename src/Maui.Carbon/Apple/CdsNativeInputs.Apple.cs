#if MACCATALYST
using Foundation;
using Microsoft.Maui.Platform;
using ObjCRuntime;
#endif
using UIKit;

namespace Maui.Carbon;

public partial class CdsNativeEntryHandler
{
    partial void Strip()
    {
        PlatformView.BorderStyle = UITextBorderStyle.None;
        PlatformView.BackgroundColor = UIColor.Clear;
        if (OperatingSystem.IsIOSVersionAtLeast(15) || OperatingSystem.IsMacCatalystVersionAtLeast(15))
            PlatformView.FocusEffect = null;
    }
}

public partial class CdsNativeEditorHandler
{
    partial void Strip()
    {
        PlatformView.BackgroundColor = UIColor.Clear;
        PlatformView.TextContainerInset = UIEdgeInsets.Zero;
        PlatformView.TextContainer.LineFragmentPadding = 0;
        if (OperatingSystem.IsIOSVersionAtLeast(15) || OperatingSystem.IsMacCatalystVersionAtLeast(15))
            PlatformView.FocusEffect = null;
    }
}

public partial class CdsNativePickerHandler
{
    partial void Strip()
    {
        PlatformView.BorderStyle = UITextBorderStyle.None;
        PlatformView.BackgroundColor = UIColor.Clear;
        if (OperatingSystem.IsIOSVersionAtLeast(15) || OperatingSystem.IsMacCatalystVersionAtLeast(15))
            PlatformView.FocusEffect = null;
    }
}
#if MACCATALYST

public partial class CdsNativePickerHandler
{
    /// <inheritdoc/>
    protected override MauiPicker CreatePlatformView() => new CdsCatalystPicker(this) { BorderStyle = UITextBorderStyle.RoundedRect };

    partial void ArmOpen() => (PlatformView as CdsCatalystPicker)?.Arm();

    partial void Open(ref bool opened)
    {
        if (PlatformView is not CdsCatalystPicker picker) return;
        picker.Open();
        opened = true;
    }

    internal void SetFocused(bool value)
    {
        if (VirtualView is { } view) view.IsFocused = value;
    }
}

/// <summary>
/// MAUI's Catalyst picker presents its list (an alert with a wheel) whenever the field begins editing, and a field begins
/// editing when Tab focuses it too. This field begins editing quietly when focus did not come from a click or a request to
/// open: it drops the begin-editing action MAUI listens to, so the field is focused (and shows its ring) with the list
/// closed. A click, Space, Enter or an arrow key then opens it by focusing the field again, this time out loud.
/// </summary>
sealed class CdsCatalystPicker(CdsNativePickerHandler handler) : MauiPicker(null)
{
    // A click focuses the field on touch up, after the touch began.
    const long ClickMilliseconds = 750;

    readonly WeakReference<CdsNativePickerHandler> _handler = new(handler);
    long? _pressedAt;
    bool _armed;
    bool _silencing;
    bool _quiet;
    bool _swallowPress;

    /// <summary>The next focus opens the list.</summary>
    public void Arm()
    {
        if (!IsFirstResponder) _armed = true;
    }

    /// <summary>Opens the list: focuses the field, or focuses it again when Tab focused it quietly.</summary>
    public void Open()
    {
        if (IsFirstResponder && !_quiet) return; // the list is already open
        if (IsFirstResponder) ResignFirstResponder();
        _armed = true;
        BecomeFirstResponder();
        _armed = false;
    }

    public override bool BecomeFirstResponder()
    {
        if (IsFirstResponder) return base.BecomeFirstResponder();
        var opens = _armed || (_pressedAt is { } at && Environment.TickCount64 - at < ClickMilliseconds);
        _armed = false;
        _pressedAt = null;
        if (opens) return base.BecomeFirstResponder();

        _silencing = true;
        bool became;
        try
        {
            became = base.BecomeFirstResponder();
        }
        finally
        {
            _silencing = false;
        }
        if (became)
        {
            _quiet = true;
            if (_handler.TryGetTarget(out var h)) h.SetFocused(true);
        }
        return became;
    }

    public override bool ResignFirstResponder()
    {
        var resigned = base.ResignFirstResponder();
        if (resigned && _quiet)
        {
            _quiet = false;
            if (_handler.TryGetTarget(out var h)) h.SetFocused(false);
        }
        return resigned;
    }

    // Begin editing sends its actions while the field becomes first responder: MAUI's would present the list.
    public override void SendAction(Selector action, NSObject? target, UIEvent? forEvent)
    {
        if (_silencing) return;
        base.SendAction(action, target, forEvent);
    }

    public override void TouchesBegan(NSSet touches, UIEvent? evt)
    {
        _pressedAt = Environment.TickCount64;
        if (_quiet && IsFirstResponder) Open();
        base.TouchesBegan(touches, evt);
    }

    public override void TouchesCancelled(NSSet touches, UIEvent? evt)
    {
        _pressedAt = null;
        base.TouchesCancelled(touches, evt);
    }

    public override void PressesBegan(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (_quiet && IsFirstResponder && AnyOpens(presses))
        {
            _swallowPress = true;
            Open();
            return;
        }
        base.PressesBegan(presses, evt);
    }

    public override void PressesEnded(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (_swallowPress)
        {
            _swallowPress = false;
            return;
        }
        base.PressesEnded(presses, evt);
    }

    static bool AnyOpens(NSSet<UIPress> presses)
    {
        foreach (var press in presses)
            if (Opens(press.Key)) return true;
        return false;
    }

    // The keys that open a focused HTML select.
    static bool Opens(UIKey? key) =>
        key is not null
        && (key.ModifierFlags & (UIKeyModifierFlags.Command | UIKeyModifierFlags.Control | UIKeyModifierFlags.Alternate)) == 0
        && key.KeyCode is UIKeyboardHidUsage.KeyboardSpacebar or UIKeyboardHidUsage.KeyboardReturnOrEnter
            or UIKeyboardHidUsage.KeypadEnter or UIKeyboardHidUsage.KeyboardDownArrow or UIKeyboardHidUsage.KeyboardUpArrow;
}
#endif
