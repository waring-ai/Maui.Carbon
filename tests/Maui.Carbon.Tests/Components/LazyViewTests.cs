namespace Maui.Carbon.Tests.Components;

public class LazyViewTests
{
    static DataTemplate Template(Action? onCreate = null) => new(() =>
    {
        onCreate?.Invoke();
        var label = new Label();
        label.SetBinding(Label.TextProperty, ".");
        return label;
    });

    [Fact]
    public void A_view_that_never_shows_builds_nothing()
    {
        var created = 0;
        var lazy = new CdsLazyView { ContentTemplate = Template(() => created++) };
        lazy.IsVisible = false;
        Assert.False(lazy.IsBuilt);
        Assert.Null(lazy.Content);
        Assert.Equal(0, created);
    }

    [Fact]
    public void Showing_builds_the_content_once_and_hiding_keeps_it()
    {
        var created = 0;
        var built = 0;
        var lazy = new CdsLazyView { IsVisible = false, ContentTemplate = Template(() => created++), BindingContext = "Review" };
        lazy.Built += (_, _) => built++;

        lazy.IsVisible = true;
        var content = Assert.IsType<Label>(lazy.Content);
        Assert.Equal("Review", content.Text);
        Assert.True(lazy.IsBuilt);

        lazy.IsVisible = false;
        lazy.IsVisible = true;
        Assert.Same(content, lazy.Content);
        Assert.Equal(1, created);
        Assert.Equal(1, built);
    }

    [Fact]
    public void Setting_the_template_does_not_build_before_visibility_is_known()
    {
        // XAML sets the template before an IsVisible binding has a value: the view must not build on the default true.
        var created = 0;
        var lazy = new CdsLazyView { ContentTemplate = Template(() => created++) };
        Assert.Equal(0, created);
        lazy.IsVisible = false;
        lazy.IsVisible = true;
        Assert.Equal(1, created);
    }

    [Fact]
    public void Build_builds_at_once_and_a_selector_is_asked_with_the_binding_context()
    {
        var lazy = new CdsLazyView { IsVisible = false, BindingContext = 2, ContentTemplate = new PickBySign() };
        var content = lazy.Build();
        Assert.IsType<BoxView>(content);
        Assert.Same(content, lazy.Build());
        Assert.False(new CdsLazyView().IsBuilt);
        Assert.Null(new CdsLazyView().Build());
    }

    sealed class PickBySign : DataTemplateSelector
    {
        protected override DataTemplate OnSelectTemplate(object item, BindableObject container) =>
            item is int n && n > 0 ? new DataTemplate(() => new BoxView()) : new DataTemplate(() => new Label());
    }
}
