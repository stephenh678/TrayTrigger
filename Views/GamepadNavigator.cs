using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;

namespace TrayTrigger.Views;

/// <summary>
/// Settings > Controls "Use a game controller in the Library" (off by default). While the Library page,
/// Game Details or a window either of them opened (Change Category, Collections, a prompt) is the window in front,
/// a controller moves around them:
/// <list type="bullet">
/// <item>D-pad or left stick: the arrow keys in the Library's views; in Game Details, to the next button that way.</item>
/// <item>A: Enter on a game (Game Details), or presses the focused button. B: Esc (back, close, clear).</item>
/// <item>X: plays the focused game. Menu (Start): its right-click menu. LB / RB: the previous or next category tab.</item>
/// <item>Y: the Library's search box, with TrayTrigger's own keyboard to type in it in Fullscreen mode (<see cref="CouchKeyboard"/>).</item>
/// <item>View: the full-screen Library, on and off. While it is on the controller is read whatever the setting says.</item>
/// </list>
/// Xbox controllers and handhelds are read through XInput, PlayStation controllers (DualShock 4, DualSense) through
/// HID. Nothing is read while any other window (a game included) is in front, and the keys only ever go to
/// TrayTrigger's own windows: nothing is sent to Windows or to another program. Once another program is in front the timer itself stops, until one of TrayTrigger's windows comes
/// back: a game gets no wake-ups from it.
/// </summary>
public sealed class GamepadNavigator
{
    private static readonly TimeSpan ActiveInterval = TimeSpan.FromMilliseconds(33);
    private static readonly TimeSpan IdleInterval = TimeSpan.FromMilliseconds(250);

    private readonly MainViewModel _main;
    private readonly Func<PadState?> _read;
    // Readings the diagnostics hand in are for TrayTrigger whatever program is in front; a real controller's are not.
    private readonly bool _madeUpReadings;
    private readonly GamepadInput _input = new();
    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private bool _reading;
    // The diagnostics run the timer themselves, with TrayTrigger in front or not.
    private bool _testRun;
    // The game focus was last on in the Library, to go back to when focus comes back without one (Game Details
    // closing hands it to the window, and a tab change can take the card away).
    private GameCardViewModel? _lastGame;
    // The control last used in the bar above the games, to go back to when Up leaves the games again.
    private IInputElement? _lastTop;
    // The window read last, to see Game Details come to the front.
    private Window? _lastWindow;
    // A opened Game Details on a game: it opens on Play. Not when it was opened with the mouse or the keyboard.
    private bool _detailsOpenedHere;

    /// <summary>
    /// A control the controller passes over: a button that opens Windows' own file or folder picker (Browse..., Choose
    /// image, New script), which a controller can't work or close, and a hotkey box, which would take the controller's
    /// moves as the keys to record. It still clicks, and Tab still reaches it.
    /// </summary>
    public static readonly DependencyProperty SkipProperty = DependencyProperty.RegisterAttached(
        "Skip", typeof(bool), typeof(GamepadNavigator), new PropertyMetadata(false));

    public static bool GetSkip(DependencyObject d) => (bool)d.GetValue(SkipProperty);
    public static void SetSkip(DependencyObject d, bool value) => d.SetValue(SkipProperty, value);

    /// <summary>
    /// A part of a window that uses Left and Right itself (Game Details' screenshot viewer, which steps through the
    /// pictures): inside it the D-pad's Left and Right are sent as the arrow keys instead of moving focus. Inherited, so
    /// it is set once on the part.
    /// </summary>
    public static readonly DependencyProperty TakesArrowsProperty = DependencyProperty.RegisterAttached(
        "TakesArrows", typeof(bool), typeof(GamepadNavigator), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    public static bool GetTakesArrows(DependencyObject d) => (bool)d.GetValue(TakesArrowsProperty);
    public static void SetTakesArrows(DependencyObject d, bool value) => d.SetValue(TakesArrowsProperty, value);

    /// <summary>
    /// A part where A pauses and resumes (Game Details' trailer viewer): inside it A is sent as Space, whatever has focus,
    /// so it never presses the Next button focus starts on. B and the D-pad close and step there. Inherited.
    /// </summary>
    public static readonly DependencyProperty AcceptPausesProperty = DependencyProperty.RegisterAttached(
        "AcceptPauses", typeof(bool), typeof(GamepadNavigator), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    public static bool GetAcceptPauses(DependencyObject d) => (bool)d.GetValue(AcceptPausesProperty);
    public static void SetAcceptPauses(DependencyObject d, bool value) => d.SetValue(AcceptPausesProperty, value);

    public GamepadNavigator(MainViewModel main, Func<PadState?>? read = null)
    {
        _main = main;
        _madeUpReadings = read != null;
        if (read == null)
        {
            var xbox = new XInputReader();
            var playStation = new PlayStationReader();
            var controllers = Combine(xbox.Read, playStation.Read, kind => _lastKind = kind);
            _read = () => IgnoreRealControllers ? null : controllers();
        }
        else _read = read;
        _timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = IdleInterval };
        _timer.Tick += (_, _) => Tick();
        main.SettingsVM.PropertyChanged += OnSettingChanged;
        main.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(MainViewModel.IsFullScreenLibrary)) Apply(); };
        // Tick stops the timer once another program is in front. TrayTrigger becoming the active program starts it, and
        // so does one of its windows taking the keyboard, for when Windows counted TrayTrigger as active all along.
        if (Application.Current is { } app) app.Activated += (_, _) => Wake();
        EventManager.RegisterClassHandler(typeof(Window), Keyboard.GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler((_, _) => Wake()), handledEventsToo: true);
        Apply();
    }

    private void Wake()
    {
        if (!_timer.IsEnabled) Apply();
    }

    /// <summary>
    /// Another program is in front, and none of TrayTrigger's windows is the active one. One that still counts as active
    /// behind it (see <see cref="FrontWindow"/>) may come back without Windows saying so: the timer goes on then, only looking.
    /// </summary>
    private static bool IsAnotherProgramInFront() =>
        Application.Current?.Windows.OfType<Window>().Any(w => w.IsActive) != true && !FrontWindow.IsThisProgramInFront();

    private void OnSettingChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(SettingsViewModel.ControllerNavigation)) Apply();
    }

    private void Apply()
    {
        _reading = false;
        if (_main.SettingsVM.ControllerNavigation || _main.IsFullScreenLibrary) _timer.Start();
        else _timer.Stop();
    }

    /// <summary>
    /// Xbox controllers (and handhelds) through XInput and PlayStation controllers through HID, as one: the buttons
    /// held on either, and the stick of the first that has one pushed. Null only when neither has a controller.
    /// </summary>
    internal static Func<PadState?> Combine(Func<PadState?> first, Func<PadState?> second, Action<PadKind>? used = null) => () =>
    {
        PadState? a = first(), b = second();
        // Which one is being used, for the glyphs: a button held or the stick pushed on it. Xbox when both are.
        if (used != null)
        {
            if (IsInUse(a)) used(PadKind.Xbox);
            else if (IsInUse(b)) used(PadKind.PlayStation);
        }
        if (a is not { } x) return b;
        if (b is not { } y) return x;
        bool xStick = x.LeftX != 0 || x.LeftY != 0;
        return new PadState((ushort)(x.Buttons | y.Buttons), xStick ? x.LeftX : y.LeftX, xStick ? x.LeftY : y.LeftY);
    };

    private static bool IsInUse(PadState? state) =>
        state is { } s && (s.Buttons != 0 || GamepadInput.DirectionOf(s) != null);

    // The kind of controller pressed last: the full-screen Library draws its buttons. Xbox until one is pressed, and
    // for a reader the diagnostics hand in.
    private PadKind _lastKind = PadKind.Xbox;

    /// <summary>For the diagnostics, which press buttons of their own: one in someone's hands meanwhile isn't read.</summary>
    internal static bool IgnoreRealControllers { get; set; }

    /// <summary>Runs the navigator's own timer whatever the setting says, for the diagnostics.</summary>
    internal void RunTimerForTest(bool run)
    {
        _reading = false;
        _testRun = run;
        if (run) _timer.Start();
        else _timer.Stop();
    }

    /// <summary>One reading; public so the diagnostics can step it with readings of their own.</summary>
    public void Tick()
    {
        // Every reading is counted, a press acted on or not: a press that opened a modal window drops what was
        // held with it once any reading has been taken inside that window (see PerformAll), however it was closed.
        _readings++;
        var window = TargetWindow();
        var state = window != null ? _read() : null;
        if (window == null || state == null)
        {
            _lastWindow = window;
            _reading = false;
            _timer.Interval = IdleInterval;
            if (window == null && !_testRun && IsAnotherProgramInFront()) _timer.Stop();
            return;
        }
        _timer.Interval = ActiveInterval;
        // Game Details just came to the front, opened with A: Play, so A again plays. Not when focus is already inside
        // it (it came back to the front, or a prompt closed), nor when it was opened with the mouse or the keyboard.
        if (window != _lastWindow)
        {
            _lastWindow = window;
            bool openedHere = _detailsOpenedHere;
            _detailsOpenedHere = false;
            if (openedHere && window is GameDetailsDialog details && !(Keyboard.FocusedElement is DependencyObject f && IsInside(f, details)))
            {
                MarkKeyboardAsLastInput();
                details.FocusPlay();
            }
        }
        long now = _clock.ElapsedMilliseconds;
        if (!_reading)
        {
            _input.Reset(state.Value, now);
            _reading = true;
            return;
        }
        var actions = _input.Update(state.Value, now);
        if (actions.Count == 0) return;
        bool repeated = _input.LastDirectionRepeated;
        // Acted on just after this reading, not inside it: a DispatcherTimer doesn't fire again until its Tick has
        // returned, and A on a game opens Game Details modally, so a press acted on in here would leave the
        // controller unread for as long as Game Details stayed open.
        window.Dispatcher.BeginInvoke(DispatcherPriority.Input, () => PerformAll(actions, window, repeated));
    }

    private void PerformAll(IReadOnlyList<PadAction> actions, Window window, bool repeated)
    {
        if (TargetWindow() != window) return; // another window came to the front in between
        CouchBarViewModel.Instance.NoteController(_lastKind);
        foreach (var action in actions)
        {
            // Counted from here, not from the reading the press was in: on a busy PC the next one can be taken before this runs.
            int reading = _readings;
            try
            {
                bool arrow = action is PadAction.Up or PadAction.Down or PadAction.Left or PadAction.Right;
                var before = arrow ? Place() : default;
                _soundMade = false;
                Perform(action, window, repeated && action is PadAction.Up or PadAction.Down or PadAction.Left or PadAction.Right);
                // A direction is heard only when it went somewhere: not at the end of the strip, nor as a page scrolls.
                if (arrow && !_soundMade && _readings == reading && Place() != before) Sound(PadSound.Move);
            }
            catch (Exception ex)
            {
                LoggingService.Info("Controller", $"{action} failed: {ex.Message}");
            }
            // A press that opened a modal window (A on a game opens Game Details) returns only once that window
            // closes, and the timer reads the controller inside it meanwhile. What else this old reading held is
            // stale by then, so it is dropped rather than acted on.
            if (_readings != reading) break;
        }
    }

    /// <summary>Plays the sounds; the diagnostics listen here instead.</summary>
    internal Action<PadSound> PlaySound { get; set; } = ControllerSounds.Play;

    // The press being acted on has made its sound.
    private bool _soundMade;

    /// <summary>
    /// The sound of what this press does, in Desktop and Fullscreen mode alike, while Settings > Controls has them on. Made before something
    /// that can open a window, as that returns only once the window closes.
    /// </summary>
    private void Sound(PadSound sound)
    {
        _soundMade = true;
        if (_main.SettingsVM.ControllerSounds) PlaySound(sound);
    }

    /// <summary>Where the D-pad is: what has focus, and the choice in an open drop-down (an editable one keeps focus in its box).</summary>
    private static (object? Focused, int Choice) Place() =>
        (Keyboard.FocusedElement, OpenDropDownOf(Keyboard.FocusedElement as DependencyObject)?.SelectedIndex ?? -1);

    private int _readings;

    /// <summary>
    /// The window in front when it is one the controller works in: the main window on the Library page, Game Details
    /// and a prompt it raises, or a window the Library opened (Change Category, Collections, Change Match, a prompt).
    /// </summary>
    private Window? TargetWindow()
    {
        if (Application.Current == null) return null;
        // On screen and really in front: a window in the tray can still be WPF's active one.
        var active = _madeUpReadings ? FrontWindow.FindActive() : FrontWindow.Find();
        return active switch
        {
            null or LaunchPopupWindow => null,
            MainWindow => _main.CurrentSection == NavSection.Library ? active : null,
            // Copy Settings' box is Game Details' own too, wherever the page was opened from.
            GameDetailsDialog or ModernDialog { Owner: GameDetailsDialog } or CopySettingsDialog { Owner: GameDetailsDialog } => active,
            // Opened from the Library (its windows are owned by the main window, so the page it is on decides).
            _ => _main.CurrentSection == NavSection.Library ? active : null,
        };
    }

    /// <param name="repeat">A direction repeated because it is held, not pressed again: it doesn't leave the games
    /// for the bar above them, nor move between that bar's rows.</param>
    private void Perform(PadAction action, Window window, bool repeat = false)
    {
        MarkKeyboardAsLastInput();
        var focused = Keyboard.FocusedElement as DependencyObject;

        // An open menu (the right-click menu on a game, a drop-down) takes the keys as it would from the keyboard.
        if (IsInMenu(focused) || OpenDropDownOf(focused) != null)
        {
            if (action == PadAction.Accept) Sound(PadSound.Select);
            else if (action is PadAction.Back or PadAction.Menu) Sound(PadSound.Back);
            // B on a drop-down the controller opened puts back what it showed: an editable one changes its choice as
            // the D-pad moves through it, and Esc alone would keep that.
            if (action is PadAction.Back or PadAction.Menu && _openedDropDown is { } opened && opened.Combo.IsDropDownOpen)
            {
                SendKey(Key.Escape);
                opened.Combo.SelectedItem = opened.Item;
                if (opened.Combo.IsEditable) opened.Combo.Text = opened.Text;
                _openedDropDown = null;
                return;
            }
            if (action == PadAction.Accept) _openedDropDown = null;
            Key? key = action switch
            {
                PadAction.Up => Key.Up, PadAction.Down => Key.Down, PadAction.Left => Key.Left, PadAction.Right => Key.Right,
                PadAction.Accept => Key.Enter, PadAction.Back or PadAction.Menu => Key.Escape,
                _ => null,
            };
            if (key is { } k) SendKey(k);
            return;
        }

        // The filter list, a popup over the main window: move through it, A ticks or presses, B closes it.
        if (window is MainWindow && focused != null && PresentationSource.FromDependencyObject(focused)?.RootVisual is { } root && root != window)
        {
            if (action == PadAction.Accept && focused is ButtonBase) Sound(PadSound.Select);
            else if (action is PadAction.Back or PadAction.Menu) Sound(PadSound.Back);
            PerformInPopup(action, focused);
            return;
        }

        if (window is MainWindow main)
        {
            // Smart Search's panel, or Search everything's (the same drawer): Up and Down choose a line, A runs it (or presses
            // the focused button), B or Y closes. Nothing goes on to the games dimmed behind it.
            if (main.AskPanel.IsOpen || main.SearchOverlay.IsOpen)
            {
                if (action is PadAction.Search)
                {
                    Sound(PadSound.Back);
                    if (main.AskPanel.IsOpen) main.AskPanel.Close();
                    else main.SearchOverlay.Close();
                    return;
                }
                Key? key = action switch
                {
                    PadAction.Up => Key.Up, PadAction.Down => Key.Down,
                    PadAction.Accept => Key.Enter, PadAction.Back => Key.Escape,
                    PadAction.Left => Key.Left, PadAction.Right => Key.Right,
                    _ => null,
                };
                if (key is { } k)
                {
                    Sound(action == PadAction.Back ? PadSound.Back : PadSound.Select);
                    SendKey(k);
                }
                return;
            }
            // Smart Search is the desktop's: in Fullscreen mode Y is always the Library's own search, with the on-screen keyboard.
            if (action == PadAction.Search && main.AskIsOn && !_main.IsFullScreenLibrary)
            {
                Sound(PadSound.Select);
                main.OpenAskOrSearch();
                return;
            }
            var library = main.LibraryPage;
            if (library.SearchKeyboard.IsOpen && PerformOnKeyboard(action, library, repeat)) return;
            bool onGame = library.IsGameFocused(focused);
            bool onTop = !onGame && library.IsInTopBar(focused);
            // The Showcase's Play, Game Details and ...: between the bar above and the strip of games below.
            bool onActions = !onGame && !onTop && library.IsInShowcaseActions(focused);
            // The game this press starts on, however focus got there (the controller, a click, or the mouse pointing at it
            // in Fullscreen mode): B or Down from the bar above, or from the search box, comes back to it.
            if (onGame && (focused as FrameworkElement)?.DataContext is GameCardViewModel pressedOn) _lastGame = pressedOn;
            switch (action)
            {
                case PadAction.Up or PadAction.Down or PadAction.Left or PadAction.Right:
                    if (onGame)
                    {
                        SendKey(ArrowFor(action));
                        // Up on the top row goes nowhere in the games: a new press goes on into the bar above them
                        // (filters, sort, views). Up held to scroll to the top stops there.
                        if (action == PadAction.Up && !repeat && ReferenceEquals(Keyboard.FocusedElement, focused)) library.FocusTopBar(_lastTop);
                    }
                    else if (onTop)
                    {
                        // Held, Left and Right run along the bar; Up and Down move a row only when pressed again.
                        if (!(repeat && action is PadAction.Up or PadAction.Down)) MoveInTopBar(action, (UIElement)focused!, library);
                    }
                    else if (onActions)
                    {
                        if (action == PadAction.Up) { if (!repeat) library.FocusTopBar(_lastTop); }
                        else if (action == PadAction.Down) library.FocusGames(_main.Library.Showcase.Current);
                        else
                        {
                            // Along the buttons; not out of them.
                            var from = (UIElement)focused!;
                            from.MoveFocus(new TraversalRequest(DirectionFor(action)));
                            if (!library.IsInShowcaseActions(Keyboard.FocusedElement as DependencyObject)) from.Focus();
                        }
                    }
                    else FocusGames(library);
                    break;
                case PadAction.Accept:
                    if (focused is ButtonBase || onGame || DropDownOf(focused) != null) Sound(PadSound.Select);
                    if (focused is ButtonBase button)
                    {
                        Press(button);
                        // Fullscreen mode's Search button put the cursor in the box, as Y does. The press is acted on just after this (at Input), so this waits for it.
                        if (button == library.FullScreenSearchButton) library.Dispatcher.BeginInvoke(DispatcherPriority.Background, library.OpenSearchKeyboard);
                    }
                    else if (DropDownOf(focused) is { } combo) OpenDropDown(combo);
                    else if (library.IsInSearchBox(focused))
                    {
                        library.OpenSearchKeyboard();
                        if (library.SearchKeyboard.IsOpen) Sound(PadSound.Select);
                    }
                    else if (onGame)
                    {
                        _detailsOpenedHere = true; // Enter on a game opens Game Details, modally, inside this call
                        SendKey(Key.Enter);
                        _detailsOpenedHere = false;
                    }
                    else if (!onTop) FocusGames(library);
                    break;
                case PadAction.Back:
                    // In the bar above the games, B goes back down to them; in the games it is Esc (clear the selection, then the search).
                    if (onTop || onActions) Sound(PadSound.Back);
                    if (onTop) FocusGames(library);
                    else if (onActions) library.FocusGames(_main.Library.Showcase.Current);
                    else
                    {
                        // On the games it may have nothing to go back from, and then it makes no sound.
                        var was = (_main.HasSelection, _main.SearchText, _main.SettingsVM.ShownViewMode);
                        SendKey(Key.Escape);
                        if (was != (_main.HasSelection, _main.SearchText, _main.SettingsVM.ShownViewMode)) Sound(PadSound.Back);
                    }
                    break;
                case PadAction.Play:
                    if (onGame && (focused as FrameworkElement)?.DataContext is GameCardViewModel game && game.LaunchCommand.CanExecute(null))
                    {
                        Sound(PadSound.Select);
                        game.LaunchCommand.Execute(null);
                    }
                    // Fullscreen mode's Apps tab: X starts the picked app, from its tile or from Launch and ..., as X plays a game.
                    else if ((onGame || onActions) && library.LaunchApp()) Sound(PadSound.Select);
                    else if (onActions && _main.Library.Showcase.PlayCommand.CanExecute(null))
                    {
                        Sound(PadSound.Select);
                        _main.Library.Showcase.PlayCommand.Execute(null);
                    }
                    break;
                case PadAction.Menu:
                    if (focused is FrameworkElement { DataContext: ShowcaseGridTile }) break; // "Show as grid" has no menu
                    if (onGame || onActions) Sound(PadSound.Select);
                    if (onGame) SendKey(Key.Apps);
                    else if (onActions) library.OpenShowcaseMenu();
                    break;
                case PadAction.View:
                    Sound(_main.IsFullScreenLibrary ? PadSound.Back : PadSound.Select);
                    _main.IsFullScreenLibrary = !_main.IsFullScreenLibrary;
                    return;
                case PadAction.Search:
                    // Pressed again while Fullscreen mode's search is open: closes it, as Ctrl+F and the Search button do.
                    if (library.IsFullScreenSearchOpen)
                    {
                        Sound(PadSound.Back);
                        library.ToggleSearch();
                        _lastTop = null;
                        return;
                    }
                    // The search box, with a keyboard to type in it in Fullscreen mode. B goes back down to the games.
                    Sound(PadSound.Select);
                    library.FocusSearchBox();
                    library.OpenSearchKeyboard();
                    if (Keyboard.FocusedElement is DependencyObject box && library.IsInTopBar(box)) _lastTop = Keyboard.FocusedElement;
                    return;
                case PadAction.PreviousTab or PadAction.NextTab or PadAction.PreviousGame or PadAction.NextGame:
                    StepTab(action, library);
                    // Returns here: the old tab's card keeps focus until the new games are laid out, and mustn't be remembered again.
                    return;
            }
            if (Keyboard.FocusedElement is FrameworkElement { DataContext: GameCardViewModel game2 } now && library.IsGameFocused(now)) _lastGame = game2;
            else if (Keyboard.FocusedElement is DependencyObject top && library.IsInTopBar(top)) _lastTop = Keyboard.FocusedElement;
            return;
        }

        // Game Details' note, typed with Fullscreen mode's keyboard: the keys take the controller until it closes.
        if (window is GameDetailsDialog notes)
        {
            if (notes.IsNotesKeyboardOpen && PerformOnNotesKeyboard(action, notes, repeat)) return;
            // A on a box on the Notes tab (the keyboard was closed with B): opens it again.
            if (action == PadAction.Accept && focused is TextBox box && notes.IsNotesTextBox(box))
            {
                notes.OpenNotesKeyboard();
                if (notes.IsNotesKeyboardOpen) Sound(PadSound.Select);
                return;
            }
        }

        // Game Details, its prompts and the Library's dialogs: move between their buttons and links, press one, or close.
        bool inside = focused != null && IsInside(focused, window);
        // Game Details or Edit Tool as the side panel: LT/RT step to the one before or after; Left with nothing further left closes it.
        if (window is ISidePanel { IsSidePanel: true } panel)
        {
            if (action is PadAction.PreviousGame or PadAction.NextGame)
            {
                int step = action == PadAction.NextGame ? 1 : -1;
                if (panel.CanStep(step)) Sound(PadSound.Move);
                panel.Step(step);
                return;
            }
            if (action == PadAction.Left && !(inside && focused is DependencyObject held && GetTakesArrows(held))
                && !(inside && PredictFocus(focused, FocusNavigationDirection.Left) is { } next && IsInside(next, window)))
            {
                Sound(PadSound.Back);
                panel.Close();
                return;
            }
        }
        switch (action)
        {
            case PadAction.Left or PadAction.Right when inside && focused is DependencyObject arrows && GetTakesArrows(arrows):
                Sound(PadSound.Move); // the screenshot or trailer before or after
                SendKey(ArrowFor(action));
                break;
            case PadAction.Accept when inside && focused is DependencyObject part && GetAcceptPauses(part):
                Sound(PadSound.Select);
                SendKey(Key.Space);
                break;
            // View, which turns the full-screen Library on and off, does the same for a screenshot or trailer: F, as in video players.
            case PadAction.View when inside && focused is DependencyObject player && GetTakesArrows(player):
                Sound(PadSound.Select);
                SendKey(Key.F);
                break;
            case PadAction.Up or PadAction.Down or PadAction.Left or PadAction.Right:
                var request = new TraversalRequest(DirectionFor(action));
                // A long page (Game Details' Overview): Up or Down past the last control on screen scrolls it instead.
                if (inside && action is PadAction.Up or PadAction.Down && ScrollInstead(action, focused!, request)) break;
                // A link in text (Data from RAWG) is a ContentElement, not a UIElement: it moves on the same way.
                if (inside && focused is UIElement element) element.MoveFocus(request);
                else if (inside && focused is ContentElement content) content.MoveFocus(request);
                else window.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
                SkipPast(request.FocusNavigationDirection, inside ? focused : null);
                break;
            case PadAction.Accept:
                if (focused is ButtonBase { } skipped && GetSkip(skipped)) break; // reached with Tab or the mouse: not pressed
                if (DropDownOf(focused) != null || focused is ButtonBase || (inside && focused is Hyperlink)) Sound(PadSound.Select);
                if (DropDownOf(focused) is { } dropDown) OpenDropDown(dropDown); // the D-pad then picks, A chooses, B closes
                else if (focused is ButtonBase button) Press(button);
                else if (inside && focused is Hyperlink) SendKey(Key.Enter); // a link opens on Enter
                else if (!inside) window.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
                break;
            case PadAction.Back:
                Sound(PadSound.Back);
                SendKey(Key.Escape);
                break;
            case PadAction.Menu:
                if (inside) SendKey(Key.Apps);
                break;
        }
    }

    /// <summary>
    /// LB and RB: the category tab before or after. LT and RT: the collection before or after. Focus goes to the games
    /// there. With none that way nothing happens: focus stays on the game it is on, and an open keyboard stays open.
    /// </summary>
    private void StepTab(PadAction action, LibraryView library)
    {
        int step = action is PadAction.NextTab or PadAction.NextGame ? 1 : -1;
        bool collections = action is PadAction.PreviousGame or PadAction.NextGame;
        if (!(collections ? _main.Library.StepCollectionTab(step) : _main.Library.StepCategoryTab(step))) return;
        Sound(PadSound.Move);
        if (library.SearchKeyboard.IsOpen) library.CloseSearchKeyboard();
        // The tab's games are laid out first, then the first gets focus (the card that had it may be gone).
        _lastGame = null;
        library.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => FocusGames(library));
    }

    /// <summary>
    /// The D-pad in the bar above the games: to the next control that way. Down past the bar goes back to the games;
    /// any other way out of it (the sidebar, another page) is not taken, and focus stays where it was.
    /// </summary>
    private void MoveInTopBar(PadAction action, UIElement from, LibraryView library)
    {
        if (action is PadAction.Left or PadAction.Right && library.MoveAlongToolbar(from, action == PadAction.Right)) return;
        from.MoveFocus(new TraversalRequest(DirectionFor(action)));
        var now = Keyboard.FocusedElement as DependencyObject;
        if (library.IsInTopBar(now) || library.IsGameFocused(now) || library.IsInShowcaseActions(now)) return;
        if (action == PadAction.Down) FocusGames(library);
        else from.Focus();
    }

    /// <summary>
    /// Fullscreen mode's search keyboard: the D-pad picks a key, A presses it, X is Backspace and Y is Space. B closes
    /// it, as does Up from its top row, and the search box keeps focus: Sort and Filters are beside it. Down from its bottom
    /// row goes on to the games found. A direction held stops at its edge. The tabs and collections work as ever, and it closes
    /// as their games take focus. View closes it and works as ever too (false).
    /// </summary>
    private bool PerformOnKeyboard(PadAction action, LibraryView library, bool repeat)
    {
        var keyboard = library.SearchKeyboard;
        switch (action)
        {
            case PadAction.Up or PadAction.Down or PadAction.Left or PadAction.Right:
                if (keyboard.Move(action)) Sound(PadSound.Move);
                else if (!repeat)
                {
                    Sound(PadSound.Move);
                    Leave(toGames: action == PadAction.Down);
                }
                return true;
            case PadAction.Accept:
                if (keyboard.PressCurrent()) Sound(PadSound.Select);
                return true;
            case PadAction.Play:
                if (keyboard.Backspace()) Sound(PadSound.Select);
                return true;
            case PadAction.Search:
                keyboard.Type(" ");
                Sound(PadSound.Select);
                return true;
            case PadAction.Back:
                Sound(PadSound.Back);
                Leave(toGames: false);
                return true;
            case PadAction.PreviousTab or PadAction.NextTab or PadAction.PreviousGame or PadAction.NextGame:
                StepTab(action, library);
                return true;
            case PadAction.View:
                library.CloseSearchKeyboard();
                return false;
            default:
                return true;
        }

        void Leave(bool toGames)
        {
            _lastTop = Keyboard.FocusedElement; // Up from the games comes back to the box
            library.CloseSearchKeyboard();
            // The games found are laid out first, then the first gets focus.
            if (toGames) library.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => FocusGames(library));
        }
    }

    /// <summary>
    /// Game Details' keyboard for a note: as the search keyboard, the D-pad picks a key, A presses it, X is Backspace and Y
    /// is Space; Menu starts a new line. B, or a direction pressed past the edge, closes it and the box keeps the cursor,
    /// so Up goes on to Done. View closes it and works as ever (false).
    /// </summary>
    private bool PerformOnNotesKeyboard(PadAction action, GameDetailsDialog dialog, bool repeat)
    {
        var keyboard = dialog.NotesKeys;
        switch (action)
        {
            case PadAction.Up or PadAction.Down or PadAction.Left or PadAction.Right:
                if (keyboard.Move(action)) Sound(PadSound.Move);
                else if (!repeat)
                {
                    Sound(PadSound.Move);
                    dialog.CloseNotesKeyboard();
                }
                return true;
            case PadAction.Accept:
                if (keyboard.PressCurrent()) Sound(PadSound.Select);
                return true;
            case PadAction.Play:
                if (keyboard.Backspace()) Sound(PadSound.Select);
                return true;
            case PadAction.Search:
                keyboard.Type(" ");
                Sound(PadSound.Select);
                return true;
            case PadAction.Menu:
                keyboard.Type(Environment.NewLine);
                Sound(PadSound.Select);
                return true;
            case PadAction.Back:
                Sound(PadSound.Back);
                dialog.CloseNotesKeyboard();
                return true;
            case PadAction.View:
                dialog.CloseNotesKeyboard();
                return false;
            default:
                return true;
        }
    }

    /// <summary>The filter list: the D-pad moves between its controls, A ticks a filter or presses a button, B closes it (Esc).</summary>
    private static void PerformInPopup(PadAction action, DependencyObject focused)
    {
        switch (action)
        {
            case PadAction.Up or PadAction.Down or PadAction.Left or PadAction.Right:
                if (focused is not UIElement element) break;
                // The panel itself holds focus when the list opens (so Esc works); the first press goes to its first control.
                if (!KeyboardNavigation.GetIsTabStop(element)) element.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
                else element.MoveFocus(new TraversalRequest(DirectionFor(action)));
                break;
            case PadAction.Accept:
                if (focused is ButtonBase button) Press(button);
                break;
            case PadAction.Back or PadAction.Menu:
                SendKey(Key.Escape);
                break;
        }
    }

    /// <summary>
    /// Up or Down in a page that scrolls: moves on to the next control that way only if it is on screen within the
    /// page. Otherwise (the next one is past the edge, or there is none in the page, only text, so WPF would jump out
    /// of it to the window's own buttons) the page scrolls a third of a screen and focus stays where it was. Returns
    /// false, to move as usual, when there is no page to scroll or it is already at that end.
    /// </summary>
    private static bool ScrollInstead(PadAction action, DependencyObject focused, TraversalRequest request)
    {
        if (ScrollerOf(focused) is not { } page) return false;
        bool down = action == PadAction.Down;
        bool canScroll = down ? page.VerticalOffset < page.ScrollableHeight - 0.5 : page.VerticalOffset > 0.5;
        if (!canScroll) return false;
        double offset = page.VerticalOffset;
        if (focused is UIElement element) element.MoveFocus(request);
        else if (focused is ContentElement content) content.MoveFocus(request);
        if (Keyboard.FocusedElement is DependencyObject now && !ReferenceEquals(now, focused) && IsOnScreenIn(now, page))
        {
            if (GetSkip(now)) SkipPast(request.FocusNavigationDirection, focused);
            return true;
        }
        // Nothing on screen that way: put focus back, then scroll (in that order, as focus scrolls its control into view).
        if (!ReferenceEquals(Keyboard.FocusedElement, focused) && focused is IInputElement back) Keyboard.Focus(back);
        page.ScrollToVerticalOffset(offset + (down ? 1 : -1) * Math.Max(40, page.ViewportHeight / 3));
        return true;
    }

    /// <summary>The page around an element that can scroll up or down: not a text box's own scroller.</summary>
    private static ScrollViewer? ScrollerOf(DependencyObject element)
    {
        for (var d = element; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
            if (d is ScrollViewer { ScrollableHeight: > 0 } scroller && scroller.TemplatedParent is not TextBoxBase) return scroller;
        return null;
    }

    /// <summary>
    /// Whether an element is inside the page and shows within what the page has on screen. A link in text (a
    /// ContentElement, with no box of its own) is measured by the text it is in.
    /// </summary>
    private static bool IsOnScreenIn(DependencyObject element, ScrollViewer page)
    {
        var d = element;
        while (d is not null and not FrameworkElement) d = LogicalTreeHelper.GetParent(d);
        if (d is not FrameworkElement fe || !fe.IsDescendantOf(page)) return false;
        var box = fe.TransformToAncestor(page).TransformBounds(new Rect(0, 0, fe.ActualWidth, fe.ActualHeight));
        return box.Bottom > 0 && box.Top < page.ViewportHeight;
    }

    /// <summary>
    /// After a move: on past any button marked <see cref="SkipProperty"/>, the same way. If there is nothing past it,
    /// focus goes back to where it was (or, with nowhere to go back to, stays put).
    /// </summary>
    private static void SkipPast(FocusNavigationDirection direction, DependencyObject? from)
    {
        for (int i = 0; i < 10 && Keyboard.FocusedElement is UIElement now && GetSkip(now); i++)
        {
            if (now.MoveFocus(new TraversalRequest(direction)) && !ReferenceEquals(Keyboard.FocusedElement, now)) continue;
            if (from is IInputElement back) Keyboard.Focus(back);
            return;
        }
    }

    /// <summary>Back to the game focus was last on, if it is still in the view, else the view's first game.</summary>
    private void FocusGames(LibraryView library)
    {
        library.FocusGames(_lastGame);
    }

    private static Key ArrowFor(PadAction a) => a switch { PadAction.Up => Key.Up, PadAction.Down => Key.Down, PadAction.Left => Key.Left, _ => Key.Right };

    private static FocusNavigationDirection DirectionFor(PadAction a) => a switch
    {
        PadAction.Up => FocusNavigationDirection.Up, PadAction.Down => FocusNavigationDirection.Down,
        PadAction.Left => FocusNavigationDirection.Left, _ => FocusNavigationDirection.Right,
    };

    private static bool IsInside(DependencyObject element, Window window) => Window.GetWindow(element) == window && element != window;

    /// <summary>Where focus would move that way from <paramref name="from"/>: from a control, or from a link in text (a ContentElement).</summary>
    internal static DependencyObject? PredictFocus(DependencyObject? from, FocusNavigationDirection direction) => from switch
    {
        UIElement element => element.PredictFocus(direction),
        ContentElement content => content.PredictFocus(direction),
        _ => null,
    };

    // The drop-down the controller opened, and what it showed then, for B to put back.
    private (ComboBox Combo, object? Item, string Text)? _openedDropDown;

    private void OpenDropDown(ComboBox combo)
    {
        _openedDropDown = (combo, combo.SelectedItem, combo.Text);
        combo.IsDropDownOpen = true;
    }

    /// <summary>A closed drop-down with focus: the ComboBox itself, or the text box inside an editable one.</summary>
    private static ComboBox? DropDownOf(DependencyObject? focused) => focused switch
    {
        ComboBox { IsEnabled: true, IsDropDownOpen: false } combo => combo,
        FrameworkElement { TemplatedParent: ComboBox { IsEnabled: true, IsDropDownOpen: false } combo } => combo,
        _ => null,
    };

    /// <summary>An open drop-down with focus on it or in its text box (an editable one keeps focus there while open).</summary>
    private static ComboBox? OpenDropDownOf(DependencyObject? focused) => focused switch
    {
        ComboBox { IsDropDownOpen: true } combo => combo,
        FrameworkElement { TemplatedParent: ComboBox { IsDropDownOpen: true } combo } => combo,
        _ => null,
    };

    private static bool IsInMenu(DependencyObject? element)
    {
        for (var d = element; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
            if (d is MenuItem or ContextMenu or ComboBoxItem) return true;
        return false;
    }

    /// <summary>Presses a button, ticks a check box or flips a switch, as a click or Space would.</summary>
    private static void Press(ButtonBase button)
    {
        if (!button.IsEnabled) return;
        var peer = UIElementAutomationPeer.CreatePeerForElement(button);
        if (peer?.GetPattern(PatternInterface.Toggle) is IToggleProvider toggle) toggle.Toggle();
        else if (peer?.GetPattern(PatternInterface.Invoke) is IInvokeProvider invoke) invoke.Invoke();
    }

    // InputManager.MostRecentInputDevice has an internal setter only; null if a later WPF drops it.
    private static readonly System.Reflection.MethodInfo? SetMostRecentInputDevice =
        typeof(InputManager).GetProperty(nameof(InputManager.MostRecentInputDevice))?.GetSetMethod(nonPublic: true);
    private static bool _ringUnavailableLogged;

    /// <summary>
    /// WPF draws the focus ring only while the keyboard was the last input, and keys sent through its input manager
    /// don't count as that, so focus moved from the controller showed no ring and you couldn't see where you were.
    /// The keyboard is made the last input before each press, as the controller stands in for it; the mouse, used
    /// again, hides the ring as it always does.
    /// </summary>
    private static void MarkKeyboardAsLastInput()
    {
        if (InputManager.Current.MostRecentInputDevice is KeyboardDevice) return;
        if (SetMostRecentInputDevice == null)
        {
            if (!_ringUnavailableLogged) LoggingService.Info("Controller", "Can't show the focus ring for the controller in this WPF version");
            _ringUnavailableLogged = true;
            return;
        }
        SetMostRecentInputDevice.Invoke(InputManager.Current, new object[] { Keyboard.PrimaryDevice });
    }

    /// <summary>A key press and release sent to the focused element through WPF's input, as the keyboard would send it.</summary>
    private static void SendKey(Key key)
    {
        var target = Keyboard.FocusedElement as DependencyObject;
        var source = target != null ? PresentationSource.FromDependencyObject(target) : null;
        source ??= Application.Current.Windows.OfType<Window>().Where(w => w.IsActive).Select(PresentationSource.FromVisual).FirstOrDefault();
        if (source == null) return;
        IsSendingKey = true;
        try
        {
            foreach (var routed in new[] { Keyboard.PreviewKeyDownEvent, Keyboard.PreviewKeyUpEvent })
                InputManager.Current.ProcessInput(new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, key) { RoutedEvent = routed });
        }
        finally
        {
            IsSendingKey = false;
        }
    }

    /// <summary>True while a controller press is being sent as a key: it isn't the keyboard being used.</summary>
    internal static bool IsSendingKey { get; private set; }
}
