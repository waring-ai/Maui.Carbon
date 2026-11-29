using Microsoft.Maui.Controls.Shapes;

namespace Maui.Carbon;

/// <summary>How an action face lays out its label and icon.</summary>
internal enum CdsActionFaceMode
{
    /// <summary>A square with a centered icon.</summary>
    IconOnly,
    /// <summary>Label on the start edge, icon pinned 16 from the end edge (Carbon's filled and outlined buttons).</summary>
    Pinned,
    /// <summary>Icon 8 after the label (Carbon's ghost buttons).</summary>
    Inline,
}

/// <summary>
/// The shared button chrome of the action components (IconButton, CopyButton, OverflowMenu, MenuButton, ComboButton):
/// a bordered fill, a label and icon laid out like <see cref="CdsButton"/>, an optional badge and a native hit
/// target. Colors come from a resolver, so each component brings its own tokens. Internal: the public controls wrap it.
/// </summary>
internal sealed class CdsActionFace : CdsControl
{
    readonly Grid _root = new();
    // The label and icon sit 1 inside the face (where a 1px border would be): the fill is on the root and the outline is
    // drawn over it, so no Border is needed (one native view less in every button). They are the root's own children, placed
    // by their margins (the icon's column is the label's end margin), so no layout of their own is needed either.
    CdsText? _label; // made when the face first shows text (icon-only faces never do)
    readonly CdsIcon _icon = new() { IsVisible = false, InputTransparent = true };
    readonly CdsHitTarget _hit;
    // The outline and the badge are created when first needed: most faces (ghost icon buttons, overflow menus) never have
    // either, and a table has one in every row.
    CdsButtonOutline? _outline;
    Border? _badge;
    CdsText? _badgeText;
    readonly CdsFocusRingSlot _ring;
    bool _suspend = true;

    string? _text;
    CdsIconName? _iconName;
    CdsGlyph? _glyph;
    CdsActionFaceMode _mode = CdsActionFaceMode.IconOnly;
    double _height = CdsSizing.Large;
    double _minWidth;
    double _iconSize = 16;
    int? _badgeCount;
    bool _isSelected;
    bool _isOpen;
    bool _rotateWhenOpen;
    bool _truncate;
    bool _expandable;
    string? _name;
    CdsAccessibilityRole _role = CdsAccessibilityRole.Button;
    Func<CdsInteractionState, CdsButtonVisuals> _resolver = static _ => new(null, null, CdsColorKeys.TextPrimary, CdsColorKeys.IconPrimary);
    Func<bool>? _openShadow;

    public CdsActionFace()
    {
        // The hit target names the face: the label and icon are hidden from assistive technology and from input.
        AutomationProperties.SetExcludedWithChildren(_icon, true);

        _hit = CreateHitTarget();
        _root.Add(_icon);
        _root.Add(_hit);
        _ring = new CdsFocusRingSlot(_root);
        HorizontalOptions = LayoutOptions.Start;
        VerticalOptions = LayoutOptions.Start;
        SetChrome(_root);
        _suspend = false;
        UpdateLayout();
    }

    /// <summary>Raised when the face is activated (click, tap, Enter, Space).</summary>
    public event EventHandler? Activated;

    /// <summary>The native hit target (focus, accessibility).</summary>
    public CdsHitTarget Hit => _hit;

    public string? Text { get => _text; set { _text = value; UpdateLayout(); } }
    public CdsIconName? Icon { get => _iconName; set { _iconName = value; UpdateLayout(); } }

    /// <summary>A custom glyph drawn when <see cref="Icon"/> is not set (icons the bundled set lacks, such as the chart toolbar's table icon).</summary>
    public CdsGlyph? Glyph { get => _glyph; set { _glyph = value; UpdateLayout(); } }
    public CdsActionFaceMode Mode { get => _mode; set { _mode = value; UpdateLayout(); } }
    public double ButtonHeight { get => _height; set { _height = value; UpdateLayout(); } }
    public double MinWidth { get => _minWidth; set { _minWidth = value; UpdateLayout(); } }
    public double IconSize { get => _iconSize; set { _iconSize = value; UpdateLayout(); } }
    public bool TruncateLabel { get => _truncate; set { _truncate = value; UpdateLayout(); } }
    public string? AccessibleName { get => _name; set { _name = value; UpdateLayout(); } }
    public CdsAccessibilityRole HitRole { get => _role; set { _role = value; UpdateLayout(); } }

    /// <summary>The button has a popup: the hit target reports expanded state.</summary>
    public bool Expandable { get => _expandable; set { _expandable = value; UpdateLayout(); } }

    /// <summary>The icon turns 180 degrees while <see cref="IsOpen"/> (menu chevrons).</summary>
    public bool RotateIconWhenOpen { get => _rotateWhenOpen; set { _rotateWhenOpen = value; UpdateRotation(animate: false); } }

    /// <summary>Gives the face the menu drop shadow while open (the overflow menu trigger).</summary>
    public bool ShadowWhenOpen { get => _openShadow is not null; set => _openShadow = value ? (() => _isOpen) : null; }

    public CdsFocusRingStyle RingStyle
    {
        get => _ring.Style;
        set
        {
            if (_ring.Style == value) return;
            _ring.SetStyle(value);
            RefreshVisuals();
        }
    }

    public Func<CdsInteractionState, CdsButtonVisuals> Resolver
    {
        get => _resolver;
        set { _resolver = value; RefreshVisuals(); }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            _isSelected = value;
            SetState(CdsInteractionState.Selected, value);
            UpdateLayout();
        }
    }

    public bool IsOpen
    {
        get => _isOpen;
        set
        {
            if (_isOpen == value) return;
            _isOpen = value;
            SetState(CdsInteractionState.Open, value);
            UpdateRotation(animate: true);
            UpdateLayout();
        }
    }

    /// <summary>Count in the badge: <c>null</c> none, 0 a dot, otherwise the number.</summary>
    public int? BadgeCount { get => _badgeCount; set { _badgeCount = value; UpdateLayout(); } }

    /// <summary>The accessible description the badge adds to the hit target: its count text while a count shows, else null.</summary>
    internal string? BadgeHint => _badgeCount is > 0 && IsEnabled ? CdsIconButtonTokens.BadgeText(_badgeCount) : null;

    /// <inheritdoc/>
    protected override void OnActivated() => Activated?.Invoke(this, EventArgs.Empty);

    /// <inheritdoc/>
    protected override void ApplyVisuals()
    {
        var v = _resolver(State);
        // The fill goes on the root, which covers the whole box: on Mac Catalyst a Border paints its background and stroke
        // half a point inside its frame, so a filled face drew 1pt smaller than its layout box (a 2pt gap in combo buttons).
        SetColor(_root, BackgroundColorProperty, v.Background);
        // The outline is drawn by hairlines on the box edge, for the same reason.
        // A border in the fill's own token (filled kinds) draws nothing visible, so only a border of another color builds the outline.
        var border = v.Border == v.Background ? null : v.Border;
        if (border is not null || _outline is not null) SetColor(EnsureOutline(), CdsButtonOutline.ColorProperty, border);
        if (_label is not null) SetColor(_label, Label.TextColorProperty, v.Foreground);
        SetColor(_icon, CdsIcon.ColorProperty, v.Icon);
        _ring.IsActive = Is(CdsInteractionState.FocusVisible);
        if (_openShadow is not null) CdsTokens.SetShadow(_root, _isOpen ? CdsColorKeys.Shadow : null, offsetY: 2, radius: 6);
    }

    void UpdateRotation(bool animate)
    {
        var target = _rotateWhenOpen && _isOpen ? 180d : 0d;
        if (Math.Abs(_icon.Rotation - target) < 0.1) return;
        if (!animate)
        {
            _icon.Rotation = target;
            return;
        }
        var from = _icon.Rotation;
        _ = CdsMotion.AnimateAsync(_icon, "CdsChevron", v => _icon.Rotation = v, from, target, CdsDuration.Fast02, CdsEasing.StandardProductive);
    }

    void UpdateLayout()
    {
        if (_suspend) return;
        var height = _height;
        var iconOnly = _mode == CdsActionFaceMode.IconOnly;
        var lineHeight = 18d;
        var iconSize = _iconSize;

        var label = iconOnly ? _label : EnsureLabel();
        if (label is not null)
        {
            label.Text = _text;
            label.LineBreakMode = _truncate ? LineBreakMode.TailTruncation : LineBreakMode.WordWrap;
            label.MaxLines = _truncate ? 1 : -1;
            label.IsVisible = !iconOnly;
        }
        _icon.Icon = _iconName;
        _icon.Glyph = _iconName is null ? _glyph : null;
        _icon.Size = iconSize;
        _icon.IsVisible = _iconName is not null || _glyph is not null;

        var padTop = Math.Min((height - lineHeight) / 2 - 1, 14);
        var iconTop = Math.Min((height - iconSize) / 2 - 1, 14) + 1;

        _root.MinimumHeightRequest = height;
        _root.MinimumWidthRequest = iconOnly ? height : _minWidth;
        if (iconOnly)
        {
            _root.WidthRequest = height;
            _root.HeightRequest = height;
            _icon.HorizontalOptions = LayoutOptions.Center;
            _icon.VerticalOptions = LayoutOptions.Center;
            _icon.Margin = Inset(default);
        }
        else
        {
            _root.WidthRequest = -1;
            _root.HeightRequest = -1;
            label!.VerticalOptions = LayoutOptions.Start;
            if (_mode == CdsActionFaceMode.Inline)
            {
                // The label's end margin keeps the icon's room (8 + icon + 15) clear.
                var iconRoom = _icon.IsVisible ? 8 + iconSize + 15 : 0;
                label.Margin = Inset(new Thickness(15, padTop, (_iconName is null ? 15 : 0) + iconRoom, padTop));
                _icon.HorizontalOptions = LayoutOptions.End;
                _icon.Margin = Inset(new Thickness(8, iconTop - 1, 15, 0));
            }
            else
            {
                label.Margin = Inset(new Thickness(15, padTop, 63, padTop));
                _icon.HorizontalOptions = LayoutOptions.End;
                _icon.Margin = Inset(new Thickness(0, iconTop - 1, 15, 0));
            }
            _icon.VerticalOptions = LayoutOptions.Start;
        }

        // Badge: a dot (8x8) at count 0, otherwise a pill with the number.
        if (_badgeCount is { } count && IsEnabled)
        {
            var (badge, badgeText) = EnsureBadge();
            badge.IsVisible = true;
            if (count <= 0)
            {
                badgeText.IsVisible = false;
                badge.Padding = 0;
                badge.WidthRequest = 8;
                badge.HeightRequest = 8;
                badge.Margin = new Thickness(0, 8, 8, 0);
            }
            else
            {
                badgeText.IsVisible = true;
                badgeText.Text = CdsIconButtonTokens.BadgeText(count);
                badge.Padding = new Thickness(4, 0, 4, 2);
                badge.WidthRequest = -1;
                badge.HeightRequest = -1;
                badge.MinimumWidthRequest = 8;
                badge.MaximumHeightRequest = 16;
                badge.Margin = new Thickness(0, 4, 4, 0);
            }
        }
        else if (_badge is not null)
        {
            _badge.IsVisible = false;
        }

        SemanticProperties.SetDescription(_hit, _name);
        // The count is announced after the name (Carbon ties the badge to the button with aria-describedby); a dot has
        // no text, so its meaning belongs in the label.
        if (BadgeHint is { } hint) SemanticProperties.SetHint(_hit, hint);
        else _hit.ClearValue(SemanticProperties.HintProperty);
        _hit.Role = _role;
        _hit.IsChecked = _role == CdsAccessibilityRole.ToggleButton ? _isSelected : false;
        _hit.IsExpanded = _expandable ? _isOpen : null;
        RefreshVisuals();
    }

    // 1 inside the face, where a 1px border would be.
    static Thickness Inset(Thickness margin) => new(margin.Left + 1, margin.Top + 1, margin.Right + 1, margin.Bottom + 1);

    CdsText EnsureLabel()
    {
        if (_label is not null) return _label;
        _label = new CdsText { LineBreakMode = LineBreakMode.WordWrap, InputTransparent = true };
        AutomationProperties.SetExcludedWithChildren(_label, true);
        _root.Children.Insert(0, _label);
        return _label;
    }

    (Border Badge, CdsText Text) EnsureBadge()
    {
        if (_badge is not null) return (_badge, _badgeText!);
        _badgeText = new CdsText(string.Empty, CdsTypeStyle.Label01, CdsTextTone.OnColor) { InputTransparent = true };
        _badge = new Border
        {
            StrokeThickness = 0,
            InputTransparent = true,
            StrokeShape = new RoundRectangle { CornerRadius = 100 },
            Content = _badgeText,
            HorizontalOptions = LayoutOptions.End,
            VerticalOptions = LayoutOptions.Start,
        };
        CdsTokens.SetColor(_badge, BackgroundColorProperty, CdsColorKeys.SupportError);
        AutomationProperties.SetExcludedWithChildren(_badge, true);
        // Above the box and outline, under the focus ring and the hit target.
        CdsParts.InsertBefore(_root, _badge, _ring.Ring, _hit);
        return (_badge, _badgeText);
    }

    CdsButtonOutline EnsureOutline()
    {
        if (_outline is not null) return _outline;
        _outline = new CdsButtonOutline();
        _root.Children.Insert(_root.Children.IndexOf(_icon) + 1, _outline);
        return _outline;
    }

    /// <inheritdoc/>
    protected override void OnPropertyChanged(string? propertyName = null)
    {
        base.OnPropertyChanged(propertyName);
        if (propertyName == IsEnabledProperty.PropertyName) UpdateLayout();
    }
}
