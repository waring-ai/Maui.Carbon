using Microsoft.Maui.Controls.Shapes;

namespace Maui.Carbon;

/// <summary>
/// Triggers an action. Use one <see cref="CdsButtonKind.Primary"/> button per view, <c>Secondary</c> or <c>Tertiary</c>
/// for supporting actions, <c>Ghost</c> for low emphasis and the danger kinds for destructive steps. Labels are
/// left-aligned; the icon is pinned to the end edge. Buttons are square and at most 320 wide, except that
/// <c>HorizontalOptions="Fill"</c> makes a full-width button (login forms, modal footers) with no maximum.
/// </summary>
public partial class CdsButton : CdsControl
{
    const double MaxWidth = 320;

    readonly Grid _root = new();
    readonly Border _box = new() { StrokeThickness = 1, StrokeShape = new Rectangle(), Padding = 0 };
    readonly Grid _layout = new() { ColumnSpacing = 0 };
    readonly CdsText _label = new() { LineBreakMode = LineBreakMode.WordWrap };
    readonly CdsPart<CdsIcon> _icon;
    readonly CdsHitTarget _hit;
    // Built when first shown: most buttons have no icon, only the outlined kinds draw the outline, and the ring shows only
    // on keyboard focus.
    readonly CdsPart<CdsButtonOutline> _outline;
    readonly CdsFocusRingSlot _ring;

    /// <summary>Creates a large primary button.</summary>
    public CdsButton()
    {
        _layout.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        _layout.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        _layout.Add(_label, 0);
        _icon = new(static () => new CdsIcon(), icon => _layout.Add(icon, 1));
        _box.Content = _layout;
        _box.InputTransparent = true;
        AutomationProperties.SetExcludedWithChildren(_box, true);

        _hit = CreateHitTarget();
        _root.Add(_box);
        _root.Add(_hit);
        _outline = new(static () => new CdsButtonOutline(), outline => CdsParts.InsertAfter(_root, outline, _box));
        _ring = new CdsFocusRingSlot(_root, CdsFocusRingStyle.Button);
        HorizontalOptions = LayoutOptions.Start;
        UpdateMaxWidth();

        SetChrome(_root);
        UpdateLayout();
    }

    /// <summary>Creates a button with a label.</summary>
    public CdsButton(string text, CdsButtonKind kind = CdsButtonKind.Primary) : this()
    {
        Text = text;
        Kind = kind;
    }

    /// <inheritdoc/>
    protected override void OnPropertyChanged([System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        base.OnPropertyChanged(propertyName);
        if (propertyName == HorizontalOptionsProperty.PropertyName) UpdateMaxWidth();
    }

    // A button is at most 20rem wide (inline-size: max-content; max-inline-size: 20rem). An app that fills a button asks for a
    // full-width one (Carbon's inline-size: 100%; max-inline-size: none in login forms, modal footers and fluid sets): the
    // cap would stop it short and MAUI would centre it in the space.
    void UpdateMaxWidth() =>
        _root.MaximumWidthRequest = HorizontalOptions.Alignment == LayoutAlignment.Fill ? double.PositiveInfinity : MaxWidth;

    /// <summary>Raised on activation (click, tap, Enter or Space), before <see cref="Command"/> runs.</summary>
    public event EventHandler? Clicked;

    /// <inheritdoc/>
    protected override void OnActivated()
    {
        if (IsSelected is { } selected) IsSelected = !selected;
        Clicked?.Invoke(this, EventArgs.Empty);
        ExecuteCommand();
        if (!string.IsNullOrEmpty(Href) && Uri.TryCreate(Href, UriKind.Absolute, out var uri))
            _ = Launcher.Default.OpenAsync(uri);
    }

    /// <inheritdoc/>
    protected override void ApplyVisuals()
    {
        var state = State;
        if (IsSelected == true) state |= CdsInteractionState.Selected;
        var v = CdsButtonTokens.Resolve(Kind, state);
        // The fill goes on the root, which covers the whole box: on Mac Catalyst a Border paints its background and stroke
        // half a point inside its frame, so a filled face drew 1pt smaller than its layout box (a 2pt gap in combo buttons).
        SetColor(_root, BackgroundColorProperty, v.Background);
        // The outline is drawn by hairlines on the box edge, for the same reason; the Border keeps its 1px (transparent)
        // stroke so the label and icon keep their inset.
        SetBrush(_box, Border.StrokeProperty, null);
        // Filled kinds give the border the fill's own token, which draws nothing visible: only build the outline for a
        // border of another color (tertiary kinds, focus).
        var border = v.Border == v.Background ? null : v.Border;
        if (border is not null) SetColor(_outline.Ensure(), CdsButtonOutline.ColorProperty, border);
        else if (_outline.View is { } outline) SetColor(outline, CdsButtonOutline.ColorProperty, null);
        SetColor(_label, Label.TextColorProperty, v.Foreground);
        if (_icon.View is { } icon) SetColor(icon, CdsIcon.ColorProperty, v.Icon);
        _ring.IsActive = Is(CdsInteractionState.FocusVisible);
    }

    void UpdateLayout()
    {
        var height = Size.Height();
        var iconOnly = IsIconOnly && Icon is not null;
        var ghost = Kind is CdsButtonKind.Ghost or CdsButtonKind.DangerGhost;
        var lineHeight = IsExpressive ? 22 : 18;
        var iconSize = IsExpressive ? 20 : 16;

        _label.TypeStyle = IsExpressive ? CdsTypeStyle.BodyCompact02 : CdsTypeStyle.BodyCompact01;
        _label.Text = Text;
        _label.IsVisible = !iconOnly;
        _icon.IsVisible = Icon is not null;
        var icon = _icon.View;
        if (icon is not null)
        {
            icon.Icon = Icon;
            icon.Size = iconSize;
        }

        // Carbon pads the label so it is centered up to lg and top-aligned for xl/2xl.
        var padTop = Math.Min((height - lineHeight) / 2 - 1, 14);
        var iconTop = Math.Min((height - iconSize) / 2 - 1, 14) + 1;

        _root.MinimumHeightRequest = height;
        if (iconOnly)
        {
            _root.WidthRequest = height;
            _root.HeightRequest = height;
            if (icon is not null)
            {
                Grid.SetColumn(icon, 0);
                Grid.SetColumnSpan(icon, 2);
                icon.HorizontalOptions = LayoutOptions.Center;
                icon.VerticalOptions = LayoutOptions.Center;
                icon.Margin = 0;
            }
        }
        else
        {
            _root.WidthRequest = -1;
            _root.HeightRequest = -1;
            _label.VerticalOptions = LayoutOptions.Start;
            if (ghost)
            {
                // Ghost: icon sits 8 after the label, 15 end padding.
                _label.Margin = new Thickness(15, padTop, Icon is null ? 15 : 0, padTop);
                if (icon is not null)
                {
                    Grid.SetColumn(icon, 1);
                    Grid.SetColumnSpan(icon, 1);
                    icon.HorizontalOptions = LayoutOptions.Start;
                    icon.Margin = new Thickness(8, iconTop - 1, 15, 0);
                }
            }
            else
            {
                // Others: 63 end padding reserves the icon column; the icon is pinned 16 from the end edge.
                _label.Margin = new Thickness(15, padTop, 63, padTop);
                if (icon is not null)
                {
                    Grid.SetColumn(icon, 0);
                    Grid.SetColumnSpan(icon, 2);
                    icon.HorizontalOptions = LayoutOptions.End;
                    icon.Margin = new Thickness(0, iconTop - 1, 16 - 1, 0);
                }
            }
            if (icon is not null) icon.VerticalOptions = LayoutOptions.Start;
        }

        // Focus ring variant depends on the kind.
        _ring.SetStyle(CdsButtonTokens.FocusRing(Kind));

        // Accessibility: icon-only buttons are named by their description; toggles report pressed state.
        var name = iconOnly ? IconDescription : Text;
        SemanticProperties.SetDescription(_hit, name);
        if (iconOnly && !string.IsNullOrEmpty(IconDescription)) ToolTipProperties.SetText(_hit, IconDescription);
        else _hit.ClearValue(ToolTipProperties.TextProperty);
        _hit.Role = !string.IsNullOrEmpty(Href) ? CdsAccessibilityRole.Link
            : IsSelected is not null ? CdsAccessibilityRole.ToggleButton
            : CdsAccessibilityRole.Button;
        _hit.IsChecked = IsSelected == true;

        RefreshVisuals();
    }
}
