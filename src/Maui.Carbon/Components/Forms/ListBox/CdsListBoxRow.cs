namespace Maui.Carbon;

/// <summary>
/// One tappable row of an open list box. Keyboard focus never moves into the list (the field keeps it): the row is
/// "highlighted" by the list's virtual focus or by the pointer. Rows match the field height, draw a 1px
/// <c>border-subtle-01</c> rule above them, fill with the hover and selected layers, and show a check mark (single select)
/// or a checkbox glyph (multi-select).
/// </summary>
internal sealed class CdsListBoxRow : CdsControl
{
    readonly Grid _root = new();
    readonly BoxView _separator = new() { HeightRequest = 1, VerticalOptions = LayoutOptions.Start, InputTransparent = true };
    readonly CdsText? _text;
    // Single select: the check mark is built when the row is first chosen; at most one row of the list is.
    readonly CdsPart<CdsIcon>? _check;
    readonly CdsCheckGlyph? _box;
    readonly CdsFocusRingSlot _ring;
    readonly CdsHitTarget _hit;
    readonly bool _multi;
    bool _selected;
    bool _mixed;
    bool _bleed;
    readonly double _inset;
    bool _highlighted;
    bool _showRing;
    bool _separatorVisible;

    public CdsListBoxRow(ListBoxEntry entry, double height, bool inline, bool multi, bool isSelected, View? content, double contentHeight = double.PositiveInfinity)
    {
        Entry = entry;
        _multi = multi;
        _selected = isSelected;
        HorizontalOptions = LayoutOptions.Fill;

        var inset = CdsListBoxTokens.RowInset(inline);
        _root.HeightRequest = height;
        // Tall fluid rows (64px) keep the text, check mark and checkbox centred in a top band (40px), as in Carbon.
        _root.Padding = new Thickness(inset, 0, inset, Math.Max(0, height - contentHeight));
        _root.ColumnSpacing = multi ? CdsSpacing.Spacing04 : CdsSpacing.Spacing03;

        var column = 0;
        if (multi)
        {
            _root.ColumnDefinitions.Add(new ColumnDefinition(16));
            _box = new CdsCheckGlyph { VerticalOptions = LayoutOptions.Center };
            _root.Add(_box, column++);
        }
        _root.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        if (content is not null)
        {
            content.VerticalOptions = LayoutOptions.Center;
            content.InputTransparent = true;
            _root.Add(content, column++);
        }
        else
        {
            _text = new CdsText(entry.Text) { LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 1, VerticalOptions = LayoutOptions.Center };
            _root.Add(_text, column++);
        }
        if (!multi)
        {
            _root.ColumnDefinitions.Add(new ColumnDefinition(16));
            var checkColumn = column;
            _check = new(static () => new CdsIcon(CdsIconName.Checkmark, 16) { InputTransparent = true }, check =>
            {
                _root.Add(check, checkColumn);
                SetColor(check, CdsIcon.ColorProperty, Entry.IsDisabled ? CdsColorKeys.IconDisabled : CdsColorKeys.IconPrimary);
            });
        }

        _inset = inset;
        _separator.Margin = new Thickness(inset, 0);
        foreach (var child in _root.Children.OfType<View>()) child.InputTransparent = true;

        // Before IsEnabled below, which applies the visuals.
        var cell = new Grid();
        _ring = new CdsFocusRingSlot(cell);
        _hit = CreateHitTarget(CdsAccessibilityRole.Option);
        _hit.IsTabStop = false;
        _hit.IsSelected = isSelected;
        SemanticProperties.SetDescription(_hit, entry.Text);
        SyncCheckedState();
        IsEnabled = !entry.IsDisabled;

        cell.Add(_root);
        cell.Add(_separator);
        cell.Add(_hit);
        if (_check is not null) _check.IsVisible = isSelected;
        SetChrome(cell);
    }

    /// <summary>The entry this row shows.</summary>
    public ListBoxEntry Entry { get; }

    /// <summary>Raised when the pointer enters (<c>true</c>) or leaves (<c>false</c>) an enabled row.</summary>
    public event EventHandler<bool>? HoverChanged;

    /// <summary>Raised when the row is chosen by tap or click.</summary>
    public event EventHandler? Chosen;

    /// <summary>The row is the chosen item (single) or checked (multi).</summary>
    public bool IsChosen
    {
        get => _selected;
        set
        {
            if (_selected == value) return;
            _selected = value;
            _hit.IsSelected = value;
            if (_check is not null) _check.IsVisible = value;
            SyncCheckedState();
            RefreshVisuals();
        }
    }

    /// <summary>The parent "select all" row is partially checked: some, not all, of the selectable items are chosen (a dash).</summary>
    public bool IsMixed
    {
        get => _mixed;
        set
        {
            if (_mixed == value) return;
            _mixed = value;
            SyncCheckedState();
            RefreshVisuals();
        }
    }

    /// <summary>The rule above the row is the parent row's bottom border, which bleeds to both edges of the list.</summary>
    public bool SeparatorBleeds
    {
        get => _bleed;
        set
        {
            if (_bleed == value) return;
            _bleed = value;
            _separator.Margin = new Thickness(value ? 0 : _inset, 0);
        }
    }

    // The parent row also reports its checked state ("mixed" when null); other rows report IsSelected only.
    void SyncCheckedState()
    {
        if (Entry.IsSelectAll) _hit.IsChecked = _mixed ? null : _selected;
    }

    /// <summary>The list's virtual focus is on this row.</summary>
    public bool IsHighlighted
    {
        get => _highlighted;
        set
        {
            if (_highlighted == value) return;
            _highlighted = value;
            RefreshVisuals();
        }
    }

    /// <summary>Show the inset focus ring (the highlight came from the keyboard).</summary>
    public bool ShowFocusRing
    {
        get => _showRing;
        set
        {
            if (_showRing == value) return;
            _showRing = value;
            RefreshVisuals();
        }
    }

    /// <summary>Whether the rule above the row is drawn.</summary>
    public bool SeparatorVisible
    {
        get => _separatorVisible;
        set
        {
            if (_separatorVisible == value) return;
            _separatorVisible = value;
            RefreshVisuals();
        }
    }

    /// <summary>The pointer is over the row.</summary>
    public bool IsPointerOver => Is(CdsInteractionState.Hover) && Entry is { IsDisabled: false };

    /// <inheritdoc/>
    protected override void OnActivated() => Chosen?.Invoke(this, EventArgs.Empty);

    /// <inheritdoc/>
    protected override void OnStateChanged(CdsInteractionState previous)
    {
        base.OnStateChanged(previous);
        if (((previous ^ State) & CdsInteractionState.Hover) != 0 && !Entry.IsDisabled)
            HoverChanged?.Invoke(this, Is(CdsInteractionState.Hover));
    }

    /// <inheritdoc/>
    protected override void ApplyVisuals()
    {
        var disabled = Entry.IsDisabled;
        var hover = Is(CdsInteractionState.Hover) && !disabled;
        var v = CdsListBoxTokens.ResolveRow(_selected, _highlighted, hover, Is(CdsInteractionState.Pressed), disabled, _multi);
        SetColor(_root, BackgroundColorProperty, v.Background);
        if (_text is not null) SetColor(_text, Label.TextColorProperty, v.Text);
        SetColor(_separator, BoxView.ColorProperty, _separatorVisible ? CdsColorKeys.BorderSubtle01 : null);
        if (_check?.View is { } check) SetColor(check, CdsIcon.ColorProperty, disabled ? CdsColorKeys.IconDisabled : CdsColorKeys.IconPrimary);
        if (_box is not null)
        {
            var state = disabled ? CdsInteractionState.Disabled : CdsInteractionState.None;
            bool? isChecked = _mixed ? null : _selected;
            var c = CdsCheckboxTokens.Resolve(state, isChecked);
            SetColor(_box, CdsCheckGlyph.BorderColorProperty, c.Border);
            SetColor(_box, CdsCheckGlyph.FillColorProperty, c.Fill);
            SetColor(_box, CdsCheckGlyph.MarkColorProperty, c.Mark);
            _box.Mark = isChecked switch { true => CdsCheckMark.Check, null => CdsCheckMark.Dash, _ => CdsCheckMark.None };
        }
        _ring.IsActive = !disabled && _highlighted && _showRing;
    }
}
