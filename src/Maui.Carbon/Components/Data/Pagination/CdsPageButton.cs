namespace Maui.Carbon;

/// <summary>Colors and sizes of the buttons shared by <see cref="CdsPagination"/> and <see cref="CdsPaginationNav"/>.</summary>
internal static class CdsPageButtonTokens
{
    /// <summary>The fill: transparent, or the hover token while hovered or pressed (not when disabled).</summary>
    public static string? Fill(bool hover, bool disabled, string hoverKey) => hover && !disabled ? hoverKey : null;

    /// <summary>Glyph color: <c>icon-primary</c>, <c>icon-disabled</c> when disabled.</summary>
    public static string Icon(bool disabled) => disabled ? CdsColorKeys.IconDisabled : CdsColorKeys.IconPrimary;

    /// <summary>Text color: <c>text-primary</c>, <c>text-disabled</c> when disabled.</summary>
    public static string Text(bool disabled) => disabled ? CdsColorKeys.TextDisabled : CdsColorKeys.TextPrimary;
}

/// <summary>
/// A flat square-ish button used by pagination: an arrow icon or a page label, optional 1px start divider, hover fill, an
/// optional active underline bar (16 wide, 4 high, <c>border-interactive</c>) and an inset focus ring. Internal building block.
/// </summary>
internal sealed class CdsPageButton : CdsControl
{
    readonly Grid _root = new();
    readonly BoxView _fill = new() { InputTransparent = true };
    // A button shows either a label (a page) or an icon (an arrow), and only some draw the divider or the active bar: each
    // part is built when it is first shown.
    readonly CdsPart<BoxView> _divider;
    readonly CdsPart<BoxView> _bar;
    readonly CdsPart<CdsText> _label;
    readonly CdsPart<CdsIcon> _icon;
    readonly CdsFocusRingSlot _ring;
    readonly CdsHitTarget _hit;
    Thickness _labelMargin;
    string _hoverKey = CdsColorKeys.LayerHover01;
    bool _active;
    bool _navDisabledStyle;

    public CdsPageButton()
    {
        _root.Add(_fill);
        _hit = CreateHitTarget();
        _root.Add(_hit);
        // [fill][divider][bar][label][icon][focus ring][hit target]
        _divider = new(static () => new BoxView { WidthRequest = 1, HorizontalOptions = LayoutOptions.Start, InputTransparent = true },
            divider => CdsParts.InsertAfter(_root, divider, _fill));
        _bar = new(static () => new BoxView { WidthRequest = CdsSpacing.Spacing05, HeightRequest = CdsSpacing.Spacing02, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.End, InputTransparent = true },
            bar => CdsParts.InsertBefore(_root, bar, _label?.View, _icon?.View, _ring?.Ring, _hit));
        _label = new(() =>
        {
            var label = new CdsText { TypeStyle = CdsTypeStyle.BodyCompact01, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center, InputTransparent = true, Margin = _labelMargin };
            AutomationProperties.SetExcludedWithChildren(label, true);
            return label;
        }, label => CdsParts.InsertBefore(_root, label, _icon?.View, _ring?.Ring, _hit));
        _icon = new(static () =>
        {
            var icon = new CdsIcon { HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center, InputTransparent = true };
            AutomationProperties.SetExcludedWithChildren(icon, true);
            return icon;
        }, icon => CdsParts.InsertBefore(_root, icon, _ring?.Ring, _hit));
        _ring = new CdsFocusRingSlot(_root);
        SetChrome(_root);
        HorizontalOptions = LayoutOptions.Start;
        VerticalOptions = LayoutOptions.Start;
    }

    public event EventHandler? Clicked;

    /// <summary>The hover token: <c>layer-hover-01</c> for the pagination bar, <c>background-hover</c> for the nav.</summary>
    public string HoverKey
    {
        get => _hoverKey;
        set
        {
            _hoverKey = value;
            RefreshVisuals();
        }
    }

    /// <summary>
    /// Draw the disabled state the PaginationNav way (<c>text-secondary</c> at 50%) instead of the Pagination way
    /// (<c>icon-disabled</c> / <c>text-disabled</c>).
    /// </summary>
    public bool UsesNavDisabledStyle
    {
        get => _navDisabledStyle;
        set
        {
            _navDisabledStyle = value;
            RefreshVisuals();
        }
    }

    public void SetIcon(CdsIconName icon)
    {
        _icon.Ensure().Icon = icon;
        _icon.IsVisible = true;
        _label.IsVisible = false;
        RefreshVisuals();
    }

    public void SetText(string text, bool active)
    {
        var label = _label.Ensure();
        label.Text = text;
        label.TypeStyle = active ? CdsTypeStyle.HeadingCompact01 : CdsTypeStyle.BodyCompact01;
        _label.IsVisible = true;
        _icon.IsVisible = false;
        _active = active;
        _bar.IsVisible = active;
        _hit.IsSelected = active;
        RefreshVisuals();
    }

    public void SetSize(double width, double height, double minWidth = 0)
    {
        _root.HeightRequest = height;
        _root.WidthRequest = width > 0 ? width : -1;
        _root.MinimumWidthRequest = minWidth;
        _labelMargin = new Thickness(width > 0 ? 0 : CdsSpacing.Spacing02, 0);
        if (_label.View is { } label) label.Margin = _labelMargin;
    }

    public bool HasStartBorder
    {
        get => _divider.IsVisible;
        set
        {
            if (value == _divider.IsVisible) return;
            _divider.IsVisible = value;
            RefreshVisuals();
        }
    }

    public void SetName(string name, string? tooltip = null)
    {
        SemanticProperties.SetDescription(_hit, name);
        if (tooltip is not null) ToolTipProperties.SetText(_hit, tooltip);
    }

    public void SetCurrent(bool current) => _hit.IsSelected = current;

    protected override void OnActivated() => Clicked?.Invoke(this, EventArgs.Empty);

    protected override void ApplyVisuals()
    {
        var disabled = Is(CdsInteractionState.Disabled);
        var hover = Is(CdsInteractionState.Hover) || Is(CdsInteractionState.Pressed);
        SetColor(_fill, BoxView.ColorProperty, CdsPageButtonTokens.Fill(hover, disabled, _hoverKey));
        var icon = _icon.View;
        var label = _label.View;
        if (_navDisabledStyle)
        {
            if (icon is not null) SetColor(icon, CdsIcon.ColorProperty, CdsPaginationNavTokens.Text(disabled));
            if (label is not null) SetColor(label, CdsText.TextColorProperty, CdsPaginationNavTokens.Text(disabled));
            var opacity = disabled ? CdsPaginationNavTokens.DisabledOpacity : 1;
            if (icon is not null) icon.Opacity = opacity;
            if (label is not null) label.Opacity = opacity;
        }
        else
        {
            if (icon is not null) SetColor(icon, CdsIcon.ColorProperty, CdsPageButtonTokens.Icon(disabled));
            if (label is not null) SetColor(label, CdsText.TextColorProperty, CdsPageButtonTokens.Text(disabled));
        }
        _ring.IsActive = Is(CdsInteractionState.FocusVisible);
        _bar.IsVisible = _active && !disabled;
        if (_bar.View is { } bar) SetColor(bar, BoxView.ColorProperty, CdsColorKeys.BorderInteractive);
        if (_divider.View is { } divider)
        {
            SetColor(divider, BoxView.ColorProperty, CdsColorKeys.BorderSubtle01);
            // Carbon drops the divider while a button has keyboard focus so the ring is not cut.
            divider.Opacity = Is(CdsInteractionState.FocusVisible) ? 0 : 1;
        }
    }
}
