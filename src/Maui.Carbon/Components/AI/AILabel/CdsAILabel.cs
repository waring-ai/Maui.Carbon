using Microsoft.Maui.Controls.Shapes;
using MauiLabel = Microsoft.Maui.Controls.Label;

namespace Maui.Carbon;

/// <summary>
/// Marks content or a field as AI-generated: a small "AI" button that opens an explainability callout, a toggletip with the AI
/// gradient (<see cref="CdsAILabelContent"/>: what the AI did, how confident it is, where the data came from, then
/// <see cref="CdsAILabelActions"/>). Use it for anything an AI generated or suggested, as the single entry point to explainability; not
/// as decoration or a generic info button (use a toggletip), and not to trigger AI actions (use a button). It always opens the same
/// click-to-open callout, and is never disabled.
/// <para>
/// The default button is a square with a 1px <c>border-inverse</c> border and semibold <c>text-primary</c> text (hover fills with
/// <c>border-inverse</c>); the inline kind is a small square before "AI" with no box, bordered when it has <see cref="TextLabel"/>.
/// Sizes are mini 16, 2xs 20, xs 24 (default), sm 32, md 40, lg 48 and xl 64; mini and 2xs get a 24 hit area. Use mini on tiles, xs
/// beside fields and table headers, larger sizes next to large type. Place it top-end of containers with a 16 margin, right after the
/// text of a legend or label, leftmost in a group of icons. When the person edits the AI value, remove the AI styling
/// (<see cref="CdsAiTreatment.Remove"/>) and set <see cref="IsRevertActive"/>: the button becomes a ghost revert icon button.
/// </para>
/// Enter, Space or a click toggle; Escape and a tap outside close the callout and focus returns to the button.
/// </summary>
[ContentProperty(nameof(Callout))]
public class CdsAILabel : CdsControl
{
    /// <summary>Bindable property for <see cref="Size"/>.</summary>
    public static readonly BindableProperty SizeProperty = BindableProperty.Create(
        nameof(Size), typeof(CdsAILabelSize), typeof(CdsAILabel), CdsAILabelSize.Xs, propertyChanged: OnChanged);

    /// <summary>Bindable property for <see cref="Kind"/>.</summary>
    public static readonly BindableProperty KindProperty = BindableProperty.Create(
        nameof(Kind), typeof(CdsAILabelKind), typeof(CdsAILabel), CdsAILabelKind.Default, propertyChanged: OnChanged);

    /// <summary>Bindable property for <see cref="AiText"/>.</summary>
    public static readonly BindableProperty AiTextProperty = BindableProperty.Create(
        nameof(AiText), typeof(string), typeof(CdsAILabel), "AI", propertyChanged: OnChanged);

    /// <summary>Bindable property for <see cref="TextLabel"/>.</summary>
    public static readonly BindableProperty TextLabelProperty = BindableProperty.Create(
        nameof(TextLabel), typeof(string), typeof(CdsAILabel), null, propertyChanged: OnChanged);

    /// <summary>Bindable property for <see cref="Label"/>.</summary>
    public static readonly BindableProperty LabelProperty = BindableProperty.Create(
        nameof(Label), typeof(string), typeof(CdsAILabel), "Show information", propertyChanged: OnChanged);

    /// <summary>Bindable property for <see cref="Placement"/>.</summary>
    public static readonly BindableProperty PlacementProperty = BindableProperty.Create(
        nameof(Placement), typeof(CdsPlacement), typeof(CdsAILabel), CdsPlacement.Bottom);

    /// <summary>Bindable property for <see cref="IsOpen"/>.</summary>
    public static readonly BindableProperty IsOpenProperty = BindableProperty.Create(
        nameof(IsOpen), typeof(bool), typeof(CdsAILabel), false, BindingMode.TwoWay,
        propertyChanged: static (b, _, n) => ((CdsAILabel)b).OnIsOpenChanged((bool)n));

    /// <summary>Bindable property for <see cref="IsRevertActive"/>.</summary>
    public static readonly BindableProperty IsRevertActiveProperty = BindableProperty.Create(
        nameof(IsRevertActive), typeof(bool), typeof(CdsAILabel), false, propertyChanged: OnChanged);

    /// <summary>Bindable property for <see cref="RevertLabel"/>.</summary>
    public static readonly BindableProperty RevertLabelProperty = BindableProperty.Create(
        nameof(RevertLabel), typeof(string), typeof(CdsAILabel), "Revert to AI input", propertyChanged: OnChanged);

    /// <summary>Bindable property for <see cref="ForegroundKey"/>.</summary>
    public static readonly BindableProperty ForegroundKeyProperty = BindableProperty.Create(
        nameof(ForegroundKey), typeof(string), typeof(CdsAILabel), null, propertyChanged: OnChanged);

    /// <summary>Bindable property for <see cref="Callout"/>.</summary>
    public static readonly BindableProperty CalloutProperty = BindableProperty.Create(
        nameof(Callout), typeof(CdsAILabelContent), typeof(CdsAILabel), null);

    readonly Grid _root = new();
    readonly Grid _face = new();
    readonly Border _box = new() { StrokeThickness = 1, StrokeShape = new Rectangle(), InputTransparent = true };
    readonly HorizontalStackLayout _content = new() { Spacing = 0, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center, InputTransparent = true };
    readonly MauiLabel _text = new() { FontFamily = CdsFonts.SansSemiBold, VerticalOptions = LayoutOptions.Center, InputTransparent = true, LineBreakMode = LineBreakMode.NoWrap };
    readonly CdsHitTarget _hit;
    // Built when first shown: the inner ring shows only on keyboard focus, the dot only in the inline kind, the text
    // after "AI" only in the inline kind with a TextLabel, and the revert button only once the person edited the value.
    readonly CdsPart<Border> _ring;
    readonly CdsPart<BoxView> _dot;
    readonly CdsPart<MauiLabel> _extra;
    readonly CdsPart<CdsIconButton> _revert;
    CdsOverlay? _overlay;
    CdsPopoverSurface? _surface;
    bool _openPending;

    /// <summary>Creates an xs default label.</summary>
    public CdsAILabel()
    {
        HorizontalOptions = LayoutOptions.Start;
        VerticalOptions = LayoutOptions.Start;
        AutomationProperties.SetExcludedWithChildren(_box, true);
        AutomationProperties.SetExcludedWithChildren(_content, true);
        _content.Add(_text);
        _dot = new(static () => new BoxView { VerticalOptions = LayoutOptions.Center, InputTransparent = true }, dot => _content.Insert(0, dot));
        _extra = new(static () => new MauiLabel { FontFamily = CdsFonts.Sans, VerticalOptions = LayoutOptions.Center, InputTransparent = true, LineBreakMode = LineBreakMode.NoWrap },
            extra => CdsParts.InsertAfter(_content, extra, _text));
        _hit = CreateHitTarget(CdsAccessibilityRole.Button);
        _face.Add(_box);
        _face.Add(_content);
        _face.Add(_hit);
        _ring = new(static () =>
        {
            var ring = new Border { StrokeThickness = 1, StrokeShape = new Rectangle(), InputTransparent = true, BackgroundColor = Colors.Transparent, Margin = new Thickness(1) };
            AutomationProperties.SetExcludedWithChildren(ring, true);
            return ring;
        }, ring => CdsParts.InsertAfter(_face, ring, _box));
        _root.Add(_face);
        _revert = new(() =>
        {
            var revert = new CdsIconButton { Kind = CdsIconButtonKind.Ghost, Icon = CdsIconName.Undo };
            revert.Clicked += (_, _) => RevertClicked?.Invoke(this, EventArgs.Empty);
            return revert;
        }, revert => _root.Add(revert));
        SetChrome(_root);
        Loaded += (_, _) =>
        {
            if (_openPending) Dispatcher.Dispatch(() => OnIsOpenChanged(true));
        };
        Unloaded += (_, _) => Hide(silent: true);
        Update();
    }

    /// <summary>Raised when the revert button is activated (<see cref="IsRevertActive"/>).</summary>
    public event EventHandler? RevertClicked;

    /// <summary>Raised after the callout closes.</summary>
    public event EventHandler? Closed;

    /// <summary>The button size: mini 16, 2xs 20, xs 24 (default), sm 32, md 40, lg 48, xl 64.</summary>
    public CdsAILabelSize Size
    {
        get => (CdsAILabelSize)GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    /// <summary>Default (a square around "AI") or inline (a small square before it, no box).</summary>
    public CdsAILabelKind Kind
    {
        get => (CdsAILabelKind)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    /// <summary>The text in the button. Default "AI".</summary>
    public string AiText
    {
        get => (string)GetValue(AiTextProperty);
        set => SetValue(AiTextProperty, value);
    }

    /// <summary>Text after "AI" in the inline kind (the bordered "inline with content" look), and its accessible name.</summary>
    public string? TextLabel
    {
        get => (string?)GetValue(TextLabelProperty);
        set => SetValue(TextLabelProperty, value);
    }

    /// <summary>What the callout explains, for the accessible name ("AI Why bx2.8x32"). Default "Show information".</summary>
    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    /// <summary>Where the callout opens relative to the button. Default <see cref="CdsPlacement.Bottom"/>; it flips when it does not fit.</summary>
    public CdsPlacement Placement
    {
        get => (CdsPlacement)GetValue(PlacementProperty);
        set => SetValue(PlacementProperty, value);
    }

    /// <summary>Whether the callout is open (two-way). A label set open before it is loaded opens when it loads.</summary>
    public bool IsOpen
    {
        get => (bool)GetValue(IsOpenProperty);
        set => SetValue(IsOpenProperty, value);
    }

    /// <summary>Swaps the button for a ghost revert icon button (the person edited the AI value).</summary>
    public bool IsRevertActive
    {
        get => (bool)GetValue(IsRevertActiveProperty);
        set => SetValue(IsRevertActiveProperty, value);
    }

    /// <summary>Tooltip and accessible name of the revert button. Default "Revert to AI input".</summary>
    public string RevertLabel
    {
        get => (string)GetValue(RevertLabelProperty);
        set => SetValue(RevertLabelProperty, value);
    }

    /// <summary>
    /// The color key (a <see cref="CdsColorKeys"/> constant) the inline kind takes for its text, square and hover outline instead of
    /// <c>text-primary</c> and <c>icon-primary</c>: Carbon's <c>currentColor</c> for a label inside a tag, which a
    /// <see cref="CdsTag"/> sets to its own text color. <c>null</c> (the default) keeps the Carbon colors. The default kind ignores it.
    /// </summary>
    public string? ForegroundKey
    {
        get => (string?)GetValue(ForegroundKeyProperty);
        set => SetValue(ForegroundKeyProperty, value);
    }

    /// <summary>The callout: an <see cref="CdsAILabelContent"/> holding the explanation and optionally actions.</summary>
    public CdsAILabelContent? Callout
    {
        get => (CdsAILabelContent?)GetValue(CalloutProperty);
        set => SetValue(CalloutProperty, value);
    }

    /// <inheritdoc/>
    protected override void OnActivated() => IsOpen = !IsOpen;

    /// <inheritdoc/>
    protected override void ApplyVisuals()
    {
        var v = CdsAILabelTokens.Resolve(Kind, !string.IsNullOrEmpty(TextLabel), State, ForegroundKey);
        SetBrush(_box, BackgroundProperty, v.Background);
        SetBrush(_box, Border.StrokeProperty, v.Border);
        _ring.IsVisible = v.InnerRing is not null;
        if (_ring.View is { } ring) SetBrush(ring, Border.StrokeProperty, v.InnerRing);
        SetColor(_text, MauiLabel.TextColorProperty, v.Text);
        if (_extra.View is { } extra) SetColor(extra, MauiLabel.TextColorProperty, v.SecondaryText);
        if (_dot.View is { } dot) SetColor(dot, BoxView.ColorProperty, v.Dot ?? CdsColorKeys.IconPrimary);
    }

    /// <summary>
    /// Builds the callout as an ordinary view without opening an overlay (no caret): for documentation and previews. The
    /// <see cref="Callout"/> is moved into it, so call this only on a label that is not currently open.
    /// </summary>
    public View CreateCalloutPreview()
    {
        var surface = CreateSurface(hasCaret: false);
        surface.HorizontalOptions = LayoutOptions.Start;
        surface.VerticalOptions = LayoutOptions.Start;
        return surface;
    }

    CdsPopoverSurface CreateSurface(bool hasCaret)
    {
        var content = Callout ?? new CdsAILabelContent();
        var surface = new CdsPopoverSurface(content, hasCaret, highContrast: false, dropShadow: false, border: false, maxWidth: 320 + 2 * CdsSpacing.Spacing06)
        {
            BindingContext = BindingContext,
        };
        var box = surface.Box;
        box.StrokeShape = new RoundRectangle { CornerRadius = 8 };
        box.StrokeThickness = 1;
        box.MinimumWidthRequest = CdsAILabelContent.MinimumWidth;
        CdsAiTreatment.Apply(box, CdsAiTokens.CalloutBackground, shadow: false);
        // The caret takes the callout fill (Carbon: --cds-ai-popover-background).
        if (surface.Children.OfType<Polygon>().FirstOrDefault() is { } caret)
            CdsTokens.SetBrush(caret, Shape.FillProperty, CdsAiTokens.CalloutBackground);
        CdsSemantics.SetGroupName(surface, CdsAILabelTokens.AccessibleName(AiText, Label, TextLabel, Kind));
        return surface;
    }

    void OnIsOpenChanged(bool open)
    {
        _hit.IsExpanded = open;
        SetState(CdsInteractionState.Open, open);
        if (open) Show();
        else Hide(silent: false);
    }

    void Show()
    {
        if (_overlay is not null) return;
        if (!IsLoaded)
        {
            _openPending = true;
            return;
        }
        _openPending = false;
        if (Callout is null) return;
        var surface = CreateSurface(hasCaret: true);
        _surface = surface;
        _overlay = CdsOverlayService.Open(surface, new CdsOverlayOptions
        {
            Anchor = _face,
            Placement = Placement,
            Offset = surface.OffsetFor(13),
            LightDismiss = true,
            CloseOnEscape = true,
            ReturnFocusTo = this,
        });
        surface.Track(_overlay);
        _overlay.Closed += OnOverlayClosed;
    }

    void Hide(bool silent)
    {
        var overlay = _overlay;
        if (overlay is null) return;
        _overlay = null;
        overlay.Closed -= OnOverlayClosed;
        overlay.Close();
        Release();
        if (!silent) Closed?.Invoke(this, EventArgs.Empty);
    }

    void OnOverlayClosed(object? sender, EventArgs e)
    {
        if (sender is CdsOverlay o) o.Closed -= OnOverlayClosed;
        _overlay = null;
        Release();
        if (IsOpen) IsOpen = false;
        Closed?.Invoke(this, EventArgs.Empty);
    }

    void Release()
    {
        // Hand the callout content back so the label can show it again.
        if (_surface is not null) _surface.Box.Content = null;
        _surface = null;
    }

    void Update()
    {
        var size = Size;
        var inline = Kind == CdsAILabelKind.Inline;
        var hasText = !string.IsNullOrEmpty(TextLabel);

        _revert.IsVisible = IsRevertActive;
        _face.IsVisible = !IsRevertActive;
        if (_revert.View is { } revert)
        {
            revert.Size = CdsAILabelTokens.RevertSize(size);
            revert.Label = RevertLabel;
        }

        _text.Text = AiText;
        _extra.IsVisible = inline && hasText;
        var extra = _extra.View;
        if (extra is not null) extra.Text = TextLabel;

        if (!inline)
        {
            var side = CdsAILabelTokens.Side(size);
            _face.WidthRequest = side;
            _face.HeightRequest = side;
            _box.StrokeShape = new Rectangle();
            _box.Margin = 0;
            _text.FontSize = CdsAILabelTokens.FontSize(size);
            _dot.IsVisible = false;
            _content.Spacing = 0;
            // mini and 2xs get a 24 hit area that extends past the box.
            var hit = CdsAILabelTokens.HitArea(size);
            var extend = Math.Max(0, (hit - side) / 2);
            _hit.Margin = new Thickness(-extend);
        }
        else
        {
            _face.WidthRequest = -1;
            _face.HeightRequest = -1;
            _box.StrokeShape = new RoundRectangle { CornerRadius = 1 };
            var fontSize = CdsAILabelTokens.InlineFontSize(size);
            _text.FontSize = fontSize;
            if (extra is not null) extra.FontSize = size == CdsAILabelSize.Md ? 14 : fontSize == 12 ? 12 : 16;
            var side = CdsAILabelTokens.InlineDot(size);
            _dot.IsVisible = true;
            var dot = _dot.Ensure();
            dot.WidthRequest = side;
            dot.HeightRequest = side;
            dot.Margin = new Thickness(0, 0, CdsAILabelTokens.InlineGap(size), 0);
            _content.Spacing = CdsSpacing.Spacing02;
            _content.Padding = hasText ? new Thickness(CdsSpacing.Spacing03, 2) : new Thickness(CdsSpacing.Spacing02, 1);
            _hit.Margin = 0;
        }
        SemanticProperties.SetDescription(_hit, CdsAILabelTokens.AccessibleName(AiText, Label, TextLabel, Kind));
        RefreshVisuals();
    }

    static void OnChanged(BindableObject b, object? o, object? n) => ((CdsAILabel)b).Update();
}
