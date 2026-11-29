using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace Maui.Carbon.Samples.Diagnostics;

/// <summary>What drive mode needs from an app: its pages, how to open one, and any commands of its own.</summary>
internal interface IDriveApp
{
    /// <summary>The page commands act on (null: the window's page).</summary>
    Page? CurrentPage { get; }

    /// <summary>Views outside the page that targets also match (the gallery's side nav), after the page.</summary>
    IEnumerable<Element> ExtraRoots { get; }

    /// <summary>The app's lines for <c>help</c>, after <c>open</c> and <c>pages</c>.</summary>
    string Help { get; }

    /// <summary>The pages <c>open</c> takes, one per line, those containing <paramref name="filter"/> when it is not empty.</summary>
    string Pages(string filter);

    /// <summary>Opens a page (throws <see cref="DriveException"/> when there is none) and says which.</summary>
    Task<string> OpenAsync(string name);

    /// <summary>Runs one of the app's own commands, or returns null when <paramref name="verb"/> is not one.</summary>
    Task<string?> TryExecuteAsync(string verb, string rest);
}

/// <summary>A command that cannot run: its message is the whole answer.</summary>
internal sealed class DriveException(string message) : Exception(message);

/// <summary>
/// Drive mode, for checking a change by hand from a script, shared by the gallery and Relay: launch with
/// <c>--drive &lt;dir&gt;</c> or CARBON_DRIVE_DIR (tools/gallery-drive.sh and tools/relay-drive.sh do this). The app stays open and runs the commands written to <c>&lt;dir&gt;/in/*.cmd</c>, one
/// per line, writing what each did to <c>&lt;dir&gt;/out/&lt;same name&gt;.txt</c> and screenshots to <c>&lt;dir&gt;/shots</c>.
/// </summary>
/// <remarks>
/// <para>Commands act on the views themselves, so they need no screen recording or accessibility permission and work
/// while the window is in the background: a tap activates the control's hit target as the platform does, a hover sets
/// the control's hover state, focus and Tab set Carbon's keyboard focus, and keys go through the page's Carbon key router.
/// What the platform does on its own (the native focus engine's Tab order, text editing inside a native input) is
/// approximated; <c>help</c> lists the commands.</para>
/// <para>A target is <c>@Type</c> (the type or a base type), <c>#AutomationId</c> and/or text (exact, else contained;
/// labels, buttons, inputs, placeholders and semantic descriptions), then an optional <c>[n]</c> for the nth match. Only
/// shown views match. A tap or hover on text acts on the Carbon control around it.</para>
/// </remarks>
internal static partial class DriveMode
{
    public static void AttachIfRequested(Window window, IDriveApp app)
    {
        var args = Environment.GetCommandLineArgs();
        var i = Array.IndexOf(args, "--drive");
        var dir = i >= 0 && i + 1 < args.Length ? args[i + 1] : Environment.GetEnvironmentVariable("CARBON_DRIVE_DIR");
        if (string.IsNullOrEmpty(dir)) return;
        var driver = new Driver(window, app, Path.GetFullPath(dir));
        // As in SnapshotRunner: launched from a shell the window may never activate, so also start from timers.
        window.Created += (_, _) => window.Dispatcher.DispatchDelayed(TimeSpan.FromSeconds(1), driver.Start);
        window.Activated += (_, _) => driver.Start();
        Application.Current?.Dispatcher.DispatchDelayed(TimeSpan.FromSeconds(3), driver.Start);
    }

    sealed record Target(string? Type, string? Id, string? Text, int Index)
    {
        public override string ToString() =>
            string.Join(' ', new[] { Type is null ? null : "@" + Type, Id is null ? null : "#" + Id, Text is null ? null : '"' + Text + '"' }
                .Where(s => s is not null)) + (Index > 1 ? $" [{Index}]" : "");
    }

    sealed partial class Driver(Window window, IDriveApp app, string dir)
    {
        // Returned by the quit command; no command prints it.
        const string Quit = "<<quit>>";

        const string Help = """
            open <page>                 go to a page (pages [filter] lists them)
            theme white|g10|g90|g100    switch theme
            tap <target>                activate the control (its hit target, button or tap gesture)
            hover <target> | unhover    set or clear the control's hover state
            focus <target>              give the control (or input) keyboard focus
            key <name>                  esc enter space up down left right home end tab pageup pagedown delete;
                                        shift+tab, shift+<key>
            type <text>                 type into the focused input, else route the characters (type-ahead)
            fill <target> = <text>      set the text of the input at or under the target
            scroll <dy> | top | bottom | to <target>
            close                       close every open overlay
            shot [name] [window|<target>]  save a PNG of the page, the whole window or one view
            find <target>               list the matches
            state <target>              the match's state, bounds and the Carbon control around it
            dump [all] [depth=N] [<target>]  the visual tree (shown views only unless all)
            hitmap <name> [step]        what the platform's hit test reaches at every step points of the window, to <name>.txt
            overlays                    the page's overlays
            wait <ms> | settle <ms>     pause, or set the pause after each action (default 300)
            quit
            Targets: @Type #AutomationId "text" [n]. Lines starting with # are comments.
            """;

        readonly string _in = Path.Combine(dir, "in");
        readonly string _out = Path.Combine(dir, "out");
        readonly string _shots = Path.Combine(dir, "shots");
        bool _started, _busy;
        int _settle = 300, _shotCount;
        CdsControl? _hovered;
        VisualElement? _focused;

        public void Start()
        {
            if (_started) return;
            _started = true;
            Directory.CreateDirectory(_in);
            Directory.CreateDirectory(_out);
            Directory.CreateDirectory(_shots);
            window.Dispatcher.StartTimer(TimeSpan.FromMilliseconds(100), () =>
            {
                _ = PollAsync();
                return true;
            });
            File.WriteAllText(Path.Combine(dir, "ready"), Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
            Console.WriteLine($"drive: reading commands from {_in}");
        }

        async Task PollAsync()
        {
            if (_busy) return;
            string[] files;
            try
            {
                files = Directory.GetFiles(_in, "*.cmd");
            }
            catch (IOException)
            {
                return;
            }
            if (files.Length == 0) return;
            Array.Sort(files, StringComparer.Ordinal);
            _busy = true;
            try
            {
                foreach (var f in files) await RunFileAsync(f);
            }
            finally
            {
                _busy = false;
            }
        }

        async Task RunFileAsync(string path)
        {
            var lines = await File.ReadAllLinesAsync(path);
            File.Delete(path);
            var output = new StringBuilder();
            var quit = false;
            foreach (var raw in lines)
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith('#')) continue;
                output.Append("> ").AppendLine(line);
                try
                {
                    var result = await ExecuteAsync(line);
                    if (result == Quit)
                    {
                        quit = true;
                        output.AppendLine("ok quitting");
                        break;
                    }
                    output.AppendLine(result);
                }
                catch (Exception ex)
                {
                    // Stop at the first failure: later commands (a screenshot of the opened menu) would mislead.
                    output.Append("error: ").AppendLine(ex is DriveException ? ex.Message : $"{ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");
                    break;
                }
            }
            var name = Path.GetFileNameWithoutExtension(path);
            var tmp = Path.Combine(_out, name + ".tmp");
            await File.WriteAllTextAsync(tmp, output.ToString());
            File.Move(tmp, Path.Combine(_out, name + ".txt"), overwrite: true);
            if (!quit) return;
            File.Delete(Path.Combine(dir, "ready"));
            Application.Current?.Quit();
        }

        async Task<string> ExecuteAsync(string line)
        {
            var space = line.IndexOf(' ', StringComparison.Ordinal);
            var verb = (space < 0 ? line : line[..space]).ToLowerInvariant();
            var rest = space < 0 ? "" : line[(space + 1)..].Trim();
            if (await app.TryExecuteAsync(verb, rest) is { } handled)
            {
                await SettleAsync();
                return handled;
            }
            switch (verb)
            {
                case "help": return app.Help.Length == 0 ? Help : Help + "\n" + app.Help;
                case "pages": return app.Pages(rest);
                case "open":
                    _hovered = null;
                    _focused = null;
                    var opened = await app.OpenAsync(rest);
                    await SettleAsync(800);
                    return opened;
                case "theme":
                    if (!Enum.TryParse<CdsThemeName>(rest, ignoreCase: true, out var theme)) throw new DriveException($"no theme '{rest}'");
                    CdsThemeManager.SetTheme(theme);
                    await SettleAsync();
                    return $"ok theme {theme}";
                case "wait":
                    await Task.Delay(Number(rest));
                    return "ok";
                case "settle":
                    _settle = Number(rest);
                    return $"ok settle {_settle} ms";
                case "find": return Find(rest);
                case "tap": return await TapAsync(rest);
                case "hover": return await HoverAsync(rest);
                case "unhover":
                    SetHover(null);
                    await SettleAsync();
                    return "ok";
                case "focus": return await FocusAsync(rest);
                case "key": return await KeyAsync(rest);
                case "type": return await TypeAsync(rest);
                case "fill": return await FillAsync(rest);
                case "scroll": return await ScrollAsync(rest);
                case "close":
                    Host()?.CloseAll();
                    await SettleAsync();
                    return "ok";
                case "shot": return await ShotAsync(rest);
                case "state": return State(rest);
                case "dump": return Dump(rest);
                case "hitmap": return HitMap(rest);
                case "overlays": return Overlays();
                case "quit": return Quit;
                default: throw new DriveException($"unknown command '{verb}' (help lists them)");
            }
        }

        static int Number(string s) =>
            int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : throw new DriveException($"'{s}' is not a number");

        Page CurrentPage => app.CurrentPage ?? window.Page ?? throw new DriveException("no page");

        CdsOverlayHost? Host() => CdsOverlayHost.Find(CurrentPage);

        async Task SettleAsync(int minimum = 0)
        {
            await Task.Delay(Math.Max(_settle, minimum));
            // Let overlays finish fading in, so a screenshot does not catch one half shown.
            if (Host() is not { } host) return;
            for (var i = 0; i < 20 && host.Overlays.Any(o => (o.Content.Parent as VisualElement)?.Opacity is < 0.99); i++)
                await Task.Delay(100);
        }

        // ---- targets ----

        [GeneratedRegex(@"\[(\d+)\]\s*$")]
        private static partial Regex IndexSuffix();

        static Target Parse(string spec)
        {
            var s = spec.Trim();
            var index = 1;
            if (IndexSuffix().Match(s) is { Success: true } m)
            {
                index = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                s = s[..m.Index].Trim();
            }
            string? type = null, id = null;
            while (s.Length > 1 && s[0] is '@' or '#')
            {
                var end = s.IndexOf(' ', StringComparison.Ordinal);
                var token = end < 0 ? s : s[..end];
                s = end < 0 ? "" : s[(end + 1)..].Trim();
                if (token[0] == '@') type = token[1..];
                else id = token[1..];
            }
            if (s.Length >= 2 && s[0] == '"' && s[^1] == '"') s = s[1..^1];
            var target = new Target(type, id, s.Length > 0 ? s : null, index);
            return target.Type is null && target.Id is null && target.Text is null ? throw new DriveException("no target given") : target;
        }

        // The page first, then the rest of the window (the gallery's side nav).
        IEnumerable<Element> Roots()
        {
            yield return CurrentPage;
            foreach (var root in app.ExtraRoots) yield return root;
        }

        static IEnumerable<Element> Descendants(Element root) =>
            ((IVisualTreeElement)root).GetVisualTreeDescendants().OfType<Element>();

        static bool Shown(Element e) => CdsDeck.IsShown(e);

        static bool IsType(Element e, string name)
        {
            for (var t = e.GetType(); t is not null; t = t.BaseType)
                if (string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static IEnumerable<string> TextsOf(Element e)
        {
            switch (e)
            {
                case Label label:
                    if (label.Text is { Length: > 0 } t) yield return t;
                    else if (label.FormattedText is { } f) yield return string.Concat(f.Spans.Select(s => s.Text));
                    break;
                case Button { Text: { Length: > 0 } bt }:
                    yield return bt;
                    break;
                case InputView input:
                    if (input.Text is { Length: > 0 } it) yield return it;
                    if (input.Placeholder is { Length: > 0 } ph) yield return ph;
                    break;
            }
            if (e is VisualElement ve && SemanticProperties.GetDescription(ve) is { Length: > 0 } d) yield return d;
        }

        List<Element> Matches(Target t)
        {
            foreach (var root in Roots())
            {
                var candidates = Descendants(root).Where(Shown)
                    .Where(e => t.Type is null || IsType(e, t.Type))
                    .Where(e => t.Id is null || string.Equals(e.AutomationId, t.Id, StringComparison.Ordinal))
                    .ToList();
                if (t.Text is { } text)
                {
                    var exact = candidates.Where(e => TextsOf(e).Any(s => string.Equals(s.Trim(), text, StringComparison.OrdinalIgnoreCase))).ToList();
                    candidates = exact.Count > 0 ? exact : candidates.Where(e => TextsOf(e).Any(s => s.Contains(text, StringComparison.OrdinalIgnoreCase))).ToList();
                }
                if (candidates.Count > 0) return candidates;
            }
            return [];
        }

        Element Resolve(string spec)
        {
            var t = Parse(spec);
            var matches = Matches(t);
            if (matches.Count == 0) throw new DriveException($"nothing shown matches {t}");
            if (t.Index > matches.Count) throw new DriveException($"{t} has {matches.Count} match(es)");
            return matches[t.Index - 1];
        }

        static CdsControl? ControlOf(Element e)
        {
            for (Element? x = e; x is not null and not Page; x = x.Parent)
                if (x is CdsControl c) return c;
            return null;
        }

        static CdsHitTarget? FirstHit(Element e) =>
            Descendants(e).OfType<CdsHitTarget>().FirstOrDefault(h => h.IsEnabled && Shown(h));

        // ---- actions ----

        async Task<string> TapAsync(string spec)
        {
            var e = Resolve(spec);
            for (Element? x = e; x is not null and not Page; x = x.Parent)
            {
                if (x is Button button)
                {
                    if (!button.IsEnabled) throw new DriveException($"{Describe(button)} is disabled");
                    var b = (IButton)button;
                    b.Pressed();
                    b.Released();
                    b.Clicked();
                    await SettleAsync();
                    return $"ok tapped {Describe(button)}{Around(button)}";
                }
                // A control's own hit target; for the matched view itself, any hit target inside it.
                if ((x == e || x is CdsControl) && FirstHit(x) is { } hit && (x == e || ControlOf(hit) == x))
                {
                    var b = (IButton)hit;
                    b.Pressed();
                    b.Released();
                    b.Clicked();
                    await SettleAsync();
                    return $"ok tapped {Describe(hit)}{Around(hit)}";
                }
                if (x is View view && view.GestureRecognizers.OfType<TapGestureRecognizer>().FirstOrDefault() is { } tap)
                {
                    SendTapped(tap, view);
                    await SettleAsync();
                    return $"ok tapped {Describe(view)} (tap gesture)";
                }
            }
            throw new DriveException($"{Describe(e)} has nothing to tap");
        }

        [DynamicDependency("SendTapped", typeof(TapGestureRecognizer))]
        static void SendTapped(TapGestureRecognizer tap, View view)
        {
            var send = typeof(TapGestureRecognizer).GetMethod("SendTapped", BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new DriveException("this MAUI version has no TapGestureRecognizer.SendTapped");
            var args = new object?[send.GetParameters().Length];
            args[0] = view;
            send.Invoke(tap, args);
        }

        [DynamicDependency("SetState", typeof(CdsControl))]
        static void SetState(CdsControl control, CdsInteractionState flags, bool on)
        {
            var set = typeof(CdsControl).GetMethod("SetState", BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new DriveException("CdsControl.SetState is gone");
            set.Invoke(control, [flags, on]);
        }

        void SetHover(CdsControl? control)
        {
            if (_hovered is { } old && old != control)
            {
                SetState(old, CdsInteractionState.Hover, false);
                SetState(old, CdsInteractionState.Pressed, false);
            }
            _hovered = control;
            if (control is not null) SetState(control, CdsInteractionState.Hover, true);
        }

        async Task<string> HoverAsync(string spec)
        {
            var e = Resolve(spec);
            var control = e as CdsControl ?? ControlOf(e) ?? throw new DriveException($"{Describe(e)} is not in a Carbon control");
            SetHover(control);
            await SettleAsync();
            return $"ok hovering {Describe(control)} state={control.State}";
        }

        void SetFocus(VisualElement? next)
        {
            if (_focused is { } old && old != next)
            {
                if (old is InputView) old.Unfocus();
                else ((IView)old).IsFocused = false;
            }
            _focused = next;
            if (next is InputView input) input.Focus();
            // As the platform reports keyboard focus on a hit target (CdsHitTarget.ReportFocus).
            else if (next is not null) ((IView)next).IsFocused = true;
        }

        static VisualElement? Focusable(Element e) =>
            e as InputView ?? (e as CdsHitTarget) ?? Descendants(e).OfType<InputView>().FirstOrDefault(Shown)
                ?? (VisualElement?)FirstHit(e) ?? (ControlOf(e) is { } c ? FirstHit(c) : null);

        async Task<string> FocusAsync(string spec)
        {
            var e = Resolve(spec);
            var target = Focusable(e) ?? throw new DriveException($"{Describe(e)} has nothing to focus");
            SetFocus(target);
            await SettleAsync();
            return $"ok focused {Describe(target)}{Around(target)}";
        }

        // Tab stops in reading order. The native focus engine orders by position too; this is close, not the same.
        List<VisualElement> TabStops()
        {
            var page = CurrentPage;
            return Descendants(page).Where(Shown)
                .Where(e => e is CdsHitTarget { IsTabStop: true, IsEnabled: true } or InputView { IsEnabled: true })
                .Cast<VisualElement>()
                .OrderBy(v => Math.Round(BoundsOf(v, page).Y / 8))
                .ThenBy(v => BoundsOf(v, page).X)
                .ToList();
        }

        async Task<string> KeyAsync(string spec)
        {
            var name = spec.Trim().ToLowerInvariant();
            var shift = name.StartsWith("shift+", StringComparison.Ordinal);
            if (shift) name = name["shift+".Length..];
            CdsKey key = name switch
            {
                "esc" or "escape" => CdsKey.Escape,
                "enter" or "return" => CdsKey.Enter,
                "space" => CdsKey.Space,
                "up" => CdsKey.Up,
                "down" => CdsKey.Down,
                "left" => CdsKey.Left,
                "right" => CdsKey.Right,
                "home" => CdsKey.Home,
                "end" => CdsKey.End,
                "tab" => CdsKey.Tab,
                "pageup" => CdsKey.PageUp,
                "pagedown" => CdsKey.PageDown,
                "delete" or "backspace" => CdsKey.Delete,
                _ => throw new DriveException($"no key '{spec}'"),
            };
            if (key == CdsKey.Tab)
            {
                var stops = TabStops();
                if (stops.Count == 0) throw new DriveException("no tab stops on the page");
                var current = _focused is not null ? stops.IndexOf(_focused) : stops.FindIndex(v => v.IsFocused);
                var next = current < 0 ? (shift ? stops.Count - 1 : 0) : (current + (shift ? stops.Count - 1 : 1)) % stops.Count;
                SetFocus(stops[next]);
                await SettleAsync();
                return $"ok focused {Describe(stops[next])}{Around(stops[next])} ({next + 1} of {stops.Count} tab stops)";
            }
            var handled = Host()?.RouteKey(new CdsKeyEventArgs(key, shift)) ?? false;
            var how = handled ? "handled by Carbon" : "not handled";
            // Unhandled Enter or Space on a focused hit target activates it, as the platform view does.
            if (!handled && key is CdsKey.Enter or CdsKey.Space && _focused is CdsHitTarget { IsEnabled: true } hit)
            {
                ((IButton)hit).Clicked();
                how = $"activated {Describe(hit)}";
            }
            await SettleAsync();
            return $"ok {(shift ? "shift+" : "")}{key}: {how}";
        }

        async Task<string> TypeAsync(string text)
        {
            if (text.Length >= 2 && text[0] == '"' && text[^1] == '"') text = text[1..^1];
            var input = _focused as InputView ?? Descendants(CurrentPage).OfType<InputView>().FirstOrDefault(i => i.IsFocused);
            if (input is not null)
            {
                input.Text = (input.Text ?? "") + text;
                await SettleAsync();
                return $"ok typed into {Describe(input)}";
            }
            var host = Host() ?? throw new DriveException("no input is focused and the page has no overlay host");
            var taken = text.Count(host.RouteCharacter);
            await SettleAsync();
            return $"ok routed {text.Length} character(s), {taken} taken";
        }

        async Task<string> FillAsync(string spec)
        {
            var eq = spec.IndexOf('=', StringComparison.Ordinal);
            if (eq < 0) throw new DriveException("fill <target> = <text>");
            var e = Resolve(spec[..eq]);
            var input = e as InputView ?? Descendants(e).OfType<InputView>().FirstOrDefault(Shown)
                ?? (ControlOf(e) is { } c ? Descendants(c).OfType<InputView>().FirstOrDefault(Shown) : null)
                ?? throw new DriveException($"{Describe(e)} has no input");
            input.Text = spec[(eq + 1)..].Trim();
            await SettleAsync();
            return $"ok {Describe(input)}";
        }

        ScrollView? MainScroll()
        {
            var page = CurrentPage;
            return (page as ContentPage)?.Content as ScrollView
                ?? Descendants(page).OfType<ScrollView>().FirstOrDefault(s => s.Orientation != ScrollOrientation.Horizontal && s.Height >= page.Height / 2 && Shown(s));
        }

        async Task<string> ScrollAsync(string spec)
        {
            if (spec.StartsWith("to ", StringComparison.OrdinalIgnoreCase))
            {
                var e = Resolve(spec[3..]);
                if (e is not VisualElement ve) throw new DriveException($"{Describe(e)} is not a view");
                var scroll = Ancestors(e).OfType<ScrollView>().FirstOrDefault() ?? throw new DriveException($"{Describe(e)} is not in a scroll view");
                await scroll.ScrollToAsync(ve, ScrollToPosition.Center, animated: false);
                await SettleAsync();
                return $"ok scrolled to {Describe(e)} (y={scroll.ScrollY:0})";
            }
            var main = MainScroll() ?? throw new DriveException("the page has no vertical scroll view");
            var max = Math.Max(0, main.ContentSize.Height - main.Height);
            var y = spec.ToLowerInvariant() switch
            {
                "top" => 0,
                "bottom" => max,
                _ => Math.Clamp(main.ScrollY + Number(spec), 0, max),
            };
            await main.ScrollToAsync(0, y, animated: false);
            await SettleAsync();
            return $"ok y={main.ScrollY:0} of {max:0}";
        }

        static IEnumerable<Element> Ancestors(Element e)
        {
            for (var x = e.Parent; x is not null; x = x.Parent) yield return x;
        }

        async Task<string> ShotAsync(string spec)
        {
            var space = spec.IndexOf(' ', StringComparison.Ordinal);
            var name = space < 0 ? spec : spec[..space];
            var what = space < 0 ? "" : spec[(space + 1)..].Trim();
            if (name.Length == 0) name = $"shot-{++_shotCount}";
            VisualElement view = what.Length == 0 ? CurrentPage
                : string.Equals(what, "window", StringComparison.OrdinalIgnoreCase) ? (window.Page ?? CurrentPage)
                : Resolve(what) as VisualElement ?? throw new DriveException($"{what} is not a view");
            var shot = await view.CaptureAsync() ?? throw new DriveException("the capture returned nothing (is the view on screen?)");
            var path = Path.Combine(_shots, name.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? name : name + ".png");
            await using (var src = await shot.OpenReadAsync(ScreenshotFormat.Png))
            await using (var dst = File.Create(path))
                await src.CopyToAsync(dst);
            return $"ok {path} ({shot.Width}x{shot.Height})";
        }

        // ---- inspection ----

        static Rect BoundsOf(VisualElement v, Element root)
        {
            double x = v.X + v.TranslationX, y = v.Y + v.TranslationY;
            for (var p = v.Parent; p is not null && p != root; p = p.Parent)
            {
                if (p is ScrollView s)
                {
                    x -= s.ScrollX;
                    y -= s.ScrollY;
                }
                if (p is VisualElement pv)
                {
                    x += pv.X + pv.TranslationX;
                    y += pv.Y + pv.TranslationY;
                }
            }
            return new Rect(x, y, v.Width, v.Height);
        }

        Element RootOf(Element e) => Ancestors(e).FirstOrDefault(a => a is Page) ?? Roots().First();

        string Describe(Element e)
        {
            var sb = new StringBuilder(e.GetType().Name);
            if (!string.IsNullOrEmpty(e.AutomationId)) sb.Append(" #").Append(e.AutomationId);
            if (TextsOf(e).FirstOrDefault() is { } text)
            {
                var flat = text.ReplaceLineEndings(" ");
                sb.Append(" \"").Append(flat.Length > 40 ? flat[..39] + "…" : flat).Append('"');
            }
            if (e is VisualElement v)
            {
                var b = BoundsOf(v, RootOf(e));
                sb.Append(CultureInfo.InvariantCulture, $" [{b.X:0},{b.Y:0} {b.Width:0}x{b.Height:0}]");
            }
            return sb.ToString();
        }

        static string Around(Element e) => ControlOf(e) is { } c && c != e ? $" in {c.GetType().Name}" : "";

        static string Flags(Element e)
        {
            var flags = new List<string>();
            if (e is VisualElement v)
            {
                if (!v.IsEnabled) flags.Add("disabled");
                if (v.IsFocused) flags.Add("focused");
                if (v.Opacity < 1) flags.Add(string.Create(CultureInfo.InvariantCulture, $"opacity={v.Opacity:0.##}"));
                if (v.InputTransparent) flags.Add("input-transparent");
            }
            if (e is CdsControl { State: not CdsInteractionState.None } c) flags.Add($"state={c.State}");
            if (e is CdsHitTarget h)
            {
                flags.Add($"role={h.Role}");
                if (h.IsChecked is { } chk) flags.Add($"checked={chk}");
                if (h.IsSelected) flags.Add("selected");
                if (h.IsExpanded is { } exp) flags.Add($"expanded={exp}");
                if (!h.IsTabStop) flags.Add("no-tab-stop");
            }
            if (e is VisualElement { Handler: null }) flags.Add("no-handler");
            return flags.Count == 0 ? "" : " (" + string.Join(", ", flags) + ")";
        }

        string Find(string spec)
        {
            var t = Parse(spec);
            var matches = Matches(t);
            if (matches.Count == 0) return $"no shown view matches {t}";
            return string.Join('\n', matches.Take(50).Select((e, i) => $"[{i + 1}] {Describe(e)}{Around(e)}{Flags(e)}"))
                + (matches.Count > 50 ? $"\n… {matches.Count - 50} more" : "");
        }

        string State(string spec)
        {
            var e = Resolve(spec);
            var sb = new StringBuilder().Append(Describe(e)).AppendLine(Flags(e));
            if (ControlOf(e) is { } c && c != e) sb.Append("in ").Append(Describe(c)).AppendLine(Flags(c));
            foreach (var hit in Descendants(e).OfType<CdsHitTarget>().Where(h => h != e).Take(5))
                sb.Append("  hit target ").Append(Describe(hit)).AppendLine(Flags(hit));
            if (e is VisualElement v && v.Handler?.PlatformView is { } native) sb.Append("native ").AppendLine(native.GetType().Name);
            return sb.ToString().TrimEnd();
        }

        string Dump(string spec)
        {
            var all = false;
            var depth = 40;
            var tokens = spec.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries).ToList();
            while (tokens.Count > 0 && (tokens[0] == "all" || tokens[0].StartsWith("depth=", StringComparison.Ordinal)))
            {
                if (tokens[0] == "all") all = true;
                else depth = Number(tokens[0]["depth=".Length..]);
                tokens = tokens.Count > 1 ? tokens[1].Split(' ', 2, StringSplitOptions.RemoveEmptyEntries).ToList() : [];
            }
            var root = tokens.Count > 0 ? Resolve(string.Join(' ', tokens)) : CurrentPage;
            var sb = new StringBuilder();
            var lines = 0;
            const int maxLines = 800;
            void Walk(Element e, int level)
            {
                if (lines >= maxLines) return;
                var children = ((IVisualTreeElement)e).GetVisualChildren().OfType<Element>().ToList();
                if (!all && CdsDeck.IsHidden(e))
                {
                    sb.Append(' ', level * 2).Append(e.GetType().Name).AppendLine(" (hidden)");
                    lines++;
                    return;
                }
                sb.Append(' ', level * 2).Append(Describe(e)).AppendLine(Flags(e));
                lines++;
                if (level >= depth)
                {
                    if (children.Count > 0) sb.Append(' ', level * 2 + 2).AppendLine($"… {children.Count} children");
                    return;
                }
                foreach (var child in children) Walk(child, level + 1);
            }
            Walk(root, 0);
            if (lines >= maxLines) sb.AppendLine($"… stopped at {maxLines} lines (dump a target or depth=N)");
            return sb.ToString().TrimEnd();
        }

        string Overlays()
        {
            if (Host() is not { } host) return "the page has no overlay host";
            if (host.Overlays.Count == 0) return "no overlays";
            return string.Join('\n', host.Overlays.Select(o =>
                $"{o.Content.GetType().Name} open={o.IsOpen} placement={o.ActualPlacement} size={o.Content.Width:0}x{o.Content.Height:0} opacity={(o.Content.Parent as VisualElement)?.Opacity:0.##}"));
        }
    }
}
