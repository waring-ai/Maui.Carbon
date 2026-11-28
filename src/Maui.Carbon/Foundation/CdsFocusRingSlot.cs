namespace Maui.Carbon;

/// <summary>
/// A control's focus ring, added to its host layout the first time it shows. Every focusable control has a ring and most
/// are never focused from the keyboard; a hidden ring would still cost a native view.
/// </summary>
/// <remarks>
/// The ring goes in just before the host's hit target (<see cref="CdsHitTarget"/>), above the control's visuals, unless
/// <c>before</c> names another view. <c>place</c> sets its grid cell, span or margin; it runs again when
/// <see cref="SetStyle"/> rebuilds the ring.
/// </remarks>
internal sealed class CdsFocusRingSlot
{
    readonly Layout _host;
    readonly Func<View?>? _before;
    readonly Action<CdsFocusRing>? _place;
    readonly bool _onTop;
    CdsFocusRingStyle _style;
    double _cornerRadius;
    string? _colorKey;
    Thickness? _margin;

    /// <summary>Describes a ring without building it.</summary>
    /// <param name="host">The layout the ring goes in (the cell of the control's visuals).</param>
    /// <param name="style">The ring variant.</param>
    /// <param name="cornerRadius">The control's corner radius.</param>
    /// <param name="before">The view the ring goes in front of, if not the host's hit target.</param>
    /// <param name="place">Sets the ring's grid position (row, column, spans) or margin once it exists.</param>
    /// <param name="onTop">Adds the ring last, above everything in the host (a host whose hit target sits under its content).</param>
    public CdsFocusRingSlot(Layout host, CdsFocusRingStyle style = CdsFocusRingStyle.Inset, double cornerRadius = 0, Func<View?>? before = null, Action<CdsFocusRing>? place = null, bool onTop = false)
    {
        _onTop = onTop;
        _host = host;
        _style = style;
        _cornerRadius = cornerRadius;
        _before = before;
        _place = place;
    }

    /// <summary>The ring, or <c>null</c> until it first shows.</summary>
    public CdsFocusRing? Ring { get; private set; }

    /// <summary>The ring variant.</summary>
    public CdsFocusRingStyle Style => _style;

    /// <summary>Shows or hides the ring; showing it the first time adds it to the host.</summary>
    public bool IsActive
    {
        get => Ring?.IsActive == true;
        set
        {
            if (value) Ensure().IsActive = true;
            else if (Ring is { } ring) ring.IsActive = false;
        }
    }

    /// <summary>The ring's margin (for example to draw it outside a box).</summary>
    public Thickness Margin
    {
        set
        {
            _margin = value;
            if (Ring is { } ring) ring.Margin = value;
        }
    }

    /// <summary>Changes the ring color (see <see cref="CdsFocusRing.SetColorKey"/>).</summary>
    public void SetColorKey(string key)
    {
        _colorKey = key;
        Ring?.SetColorKey(key);
    }

    /// <summary>Changes the variant; a ring that exists is rebuilt in its place.</summary>
    public void SetStyle(CdsFocusRingStyle style, double cornerRadius = 0)
    {
        if (style == _style && Math.Abs(cornerRadius - _cornerRadius) < 0.1) return;
        _style = style;
        _cornerRadius = cornerRadius;
        if (Ring is not { } old) return;
        var index = _host.Children.IndexOf(old);
        var active = old.IsActive;
        _host.Children.Remove(old);
        var ring = Create();
        ring.IsActive = active;
        if (index >= 0) _host.Children.Insert(index, ring);
        else _host.Children.Add(ring);
    }

    /// <summary>Drops a ring that was shown and hidden again, as if it had never been built (see <see cref="CdsPart{T}.ReleaseHidden"/>).</summary>
    public void ReleaseInactive()
    {
        if (Ring is not { IsActive: false } ring) return;
        _host.Children.Remove(ring);
        Ring = null;
    }

    /// <summary>Takes over a ring another slot built that the caller has already moved into this slot's host.</summary>
    public void Adopt(CdsFocusRing ring)
    {
        if (_margin is { } margin) ring.Margin = margin;
        Ring = ring;
    }

    /// <summary>Builds the ring (hidden) and adds it to the host if it does not exist yet, and returns it.</summary>
    public CdsFocusRing Ensure()
    {
        if (Ring is { } ring) return ring;
        ring = Create();
        if (_onTop) _host.Children.Add(ring);
        else CdsParts.InsertBefore(_host, ring, _before?.Invoke() ?? _host.Children.OfType<CdsHitTarget>().FirstOrDefault());
        return ring;
    }

    CdsFocusRing Create()
    {
        var ring = new CdsFocusRing(_style, _cornerRadius);
        if (_margin is { } margin) ring.Margin = margin;
        if (_colorKey is { } key) ring.SetColorKey(key);
        _place?.Invoke(ring);
        Ring = ring;
        return ring;
    }
}
