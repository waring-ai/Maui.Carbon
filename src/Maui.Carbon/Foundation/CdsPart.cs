namespace Maui.Carbon;

/// <summary>
/// A part of a control that is built the first time it is shown: an icon, a message, an outline or a badge that most
/// instances never show.
/// </summary>
/// <remarks>
/// A view in the tree gets a handler and a native view even while <see cref="VisualElement.IsVisible"/> is false, and on
/// Mac Catalyst a page's load time and memory grow with its native views (about 0.9 ms and 35 KB each in the gallery
/// walk). So a part that is hidden in the common case is created on demand rather than in the constructor.
/// <para>Configure the part where it is shown (<c>if (_icon.View is { } icon) ...</c>, or after <see cref="Ensure"/>): a
/// part that does not exist yet has nothing to update, and gets its settings when it is first shown.</para>
/// </remarks>
/// <typeparam name="T">The part's view.</typeparam>
internal sealed class CdsPart<T> where T : View
{
    readonly Func<T> _create;
    readonly Action<T> _attach;

    /// <summary>Describes a part without building it.</summary>
    /// <param name="create">Builds the view.</param>
    /// <param name="attach">Adds the new view to its layout (see <see cref="CdsParts.InsertBefore"/> to keep z and Tab order).</param>
    public CdsPart(Func<T> create, Action<T> attach)
    {
        _create = create;
        _attach = attach;
    }

    /// <summary>The view, or <c>null</c> until the part is first shown.</summary>
    public T? View { get; private set; }

    /// <summary>Builds and attaches the view if it does not exist yet, and returns it.</summary>
    public T Ensure()
    {
        if (View is { } view) return view;
        view = _create();
        View = view;
        _attach(view);
        return view;
    }

    /// <summary>
    /// Drops a part that was built and hidden again, as if it had never been built (the next <see cref="Ensure"/> builds a
    /// new one). For a control whose setup passed through a state that showed the part before it had native views.
    /// </summary>
    public void ReleaseHidden()
    {
        if (View is not { IsVisible: false } view) return;
        (view.Parent as Layout)?.Remove(view);
        View = null;
    }

    /// <summary>Whether the part shows. Setting it to true builds the part; setting it to false leaves an unbuilt part unbuilt.</summary>
    public bool IsVisible
    {
        get => View?.IsVisible == true;
        set
        {
            if (value) Ensure().IsVisible = true;
            else if (View is { } view) view.IsVisible = false;
        }
    }
}

/// <summary>Helpers for parts built on demand (<see cref="CdsPart{T}"/>, <see cref="CdsFocusRingSlot"/>).</summary>
internal static class CdsParts
{
    /// <summary>
    /// Inserts <paramref name="view"/> into <paramref name="layout"/> just before the first of <paramref name="anchors"/>
    /// that is in it, or at the end when none is, so a part built later keeps the z order (and Tab and screen-reader
    /// order) it would have had from the constructor.
    /// </summary>
    public static void InsertBefore(Layout layout, View view, params View?[] anchors)
    {
        foreach (var anchor in anchors)
        {
            if (anchor is null) continue;
            var index = layout.Children.IndexOf(anchor);
            if (index < 0) continue;
            layout.Children.Insert(index, view);
            return;
        }
        layout.Children.Add(view);
    }

    /// <summary>
    /// Shows or hides <paramref name="view"/>, which joins its layout (through <paramref name="place"/>) only the first time
    /// it shows: a hidden view in the tree still costs its handler and native views. For views a control keeps as fields
    /// (or exposes) that most instances never show.
    /// </summary>
    public static void SetShown(View view, bool show, Action<View> place)
    {
        if (show && view.Parent is null) place(view);
        // Hidden before it has native views (an object initializer hiding what the constructor showed), it leaves the tree
        // again; once it has them it keeps them.
        else if (!show && view.Handler is null && view.Parent is Layout parent) parent.Remove(view);
        view.IsVisible = show;
    }

    /// <summary>Inserts <paramref name="view"/> into <paramref name="layout"/> just after <paramref name="anchor"/>, or at the start when it is not there.</summary>
    public static void InsertAfter(Layout layout, View view, View? anchor)
    {
        var index = anchor is null ? -1 : layout.Children.IndexOf(anchor);
        layout.Children.Insert(index + 1, view);
    }
}
