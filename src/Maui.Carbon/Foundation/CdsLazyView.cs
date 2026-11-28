namespace Maui.Carbon;

/// <summary>
/// A view that builds its content from <see cref="ContentTemplate"/> the first time it shows, and keeps it from then on. Use
/// it for content that is often never shown: the later steps of a wizard, a panel that opens on demand, an advanced section,
/// the empty or error state of a list. A hidden view still gets its handler and native views on iOS, Mac Catalyst, Android
/// and Windows, so content kept in the tree behind <c>IsVisible="False"</c> costs its full creation time and memory even
/// when nobody looks at it; a lazy view that never shows costs one empty view.
/// <code>
/// &lt;cds:CdsLazyView IsVisible="{Binding IsReviewStep}"&gt;
///     &lt;DataTemplate x:DataType="vm:CreateIssueViewModel"&gt;
///         &lt;cds:CdsStructuredList ... /&gt;
///     &lt;/DataTemplate&gt;
/// &lt;/cds:CdsLazyView&gt;
/// </code>
/// </summary>
/// <remarks>
/// <para>The content is built when the view's own <see cref="VisualElement.IsVisible"/> turns true, or when the view gets
/// its handler while visible (so a binding that settles on <c>true</c> builds it once, before its native views exist). It is
/// never built while the view is hidden, and never rebuilt: hiding the view again keeps the content and its state.
/// <see cref="Build"/> builds it at once, for code that needs the content before it shows.</para>
/// <para>The content inherits the view's binding context. Names inside the template (<c>x:Name</c>) belong to the template,
/// not the page: reach them from <see cref="Built"/> with <c>lazy.Content.FindByName&lt;T&gt;(name)</c>. A
/// <see cref="DataTemplateSelector"/> is asked with the binding context.</para>
/// <para>To switch among several large views that are all used often, keep them built in a <see cref="CdsDeck"/> instead.</para>
/// </remarks>
[ContentProperty(nameof(ContentTemplate))]
public class CdsLazyView : ContentView
{
    /// <summary>Bindable property for <see cref="ContentTemplate"/>.</summary>
    public static readonly BindableProperty ContentTemplateProperty = BindableProperty.Create(
        nameof(ContentTemplate), typeof(DataTemplate), typeof(CdsLazyView), null,
        propertyChanged: static (b, _, _) => ((CdsLazyView)b).OnTemplateChanged());

    /// <summary>The content to build the first time the view shows (the content property).</summary>
    public DataTemplate? ContentTemplate
    {
        get => (DataTemplate?)GetValue(ContentTemplateProperty);
        set => SetValue(ContentTemplateProperty, value);
    }

    /// <summary>Whether the content has been built.</summary>
    public bool IsBuilt { get; private set; }

    /// <summary>Raised once, right after the content is built and placed (before it gets native views).</summary>
    public event EventHandler? Built;

    /// <summary>Builds the content now if it has not been built (and there is a template); returns it.</summary>
    public View? Build()
    {
        if (IsBuilt) return Content;
        var template = ContentTemplate is DataTemplateSelector selector ? selector.SelectTemplate(BindingContext, this) : ContentTemplate;
        if (template?.CreateContent() is not View content) return null;
        IsBuilt = true;
        Content = content;
        Built?.Invoke(this, EventArgs.Empty);
        return content;
    }

    /// <inheritdoc/>
    protected override void OnPropertyChanged(string? propertyName = null)
    {
        base.OnPropertyChanged(propertyName);
        if (propertyName == IsVisibleProperty.PropertyName && IsVisible) Build();
    }

    /// <inheritdoc/>
    protected override void OnHandlerChanging(HandlerChangingEventArgs args)
    {
        base.OnHandlerChanging(args);
        // Before the children get handlers: content built here never had a hidden moment.
        if (args.NewHandler is not null && IsVisible) Build();
    }

    void OnTemplateChanged()
    {
        if (!IsBuilt && IsVisible && Handler is not null) Build();
    }
}
