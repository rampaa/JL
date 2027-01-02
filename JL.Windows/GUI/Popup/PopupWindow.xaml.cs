using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using JL.Core.Audio;
using JL.Core.Config;
using JL.Core.Dicts;
using JL.Core.External;
using JL.Core.External.AnkiConnect;
using JL.Core.Japanese;
using JL.Core.Lookup;
using JL.Core.Mining;
using JL.Core.Statistics;
using JL.Core.Utilities;
using JL.Core.Utilities.Bool;
using JL.Windows.Backlog;
using JL.Windows.Config;
using JL.Windows.Interop;
using JL.Windows.SpeechSynthesis;
using JL.Windows.Utilities;
using Point = System.Windows.Point;
using Rectangle = System.Drawing.Rectangle;
using Screen = System.Windows.Forms.Screen;

namespace JL.Windows.GUI.Popup;

/// <summary>
/// Interaction logic for PopupWindow.xaml
/// </summary>
internal sealed partial class PopupWindow : IDisposable
{
    private bool _contextMenuIsOpening; // = false;

    public TextBox? PreviousTextBox { get; private set; }
    private TextBox? _lastInteractedTextBox;

    private int _listViewItemIndex; // 0
    private int _listViewItemIndexAfterContextMenuIsClosed; // 0
    private int _firstVisibleListViewItemIndex; // 0

    public int CurrentSourceTextCharPosition { get; private set; }
    private int _lookupStartPosition; // Text box offset, before narrowing the source to a backlog entry.
    private int _lastCharPosition = -1;

    private string _currentSourceText = "";

    private readonly DispatcherTimer _lookupDelayTimer;
    private readonly DispatcherTimer _enableMiningModeTimer;

    public Button AllDictionaryTabButton { get; } = new()
    {
        Name = nameof(AllDictionaryTabButton),
        Content = "All",
        Margin = new Thickness(),
        Background = Brushes.DodgerBlue,
        Cursor = Cursors.Arrow,
        VerticalAlignment = VerticalAlignment.Top,
        VerticalContentAlignment = VerticalAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Left,
        HorizontalContentAlignment = HorizontalAlignment.Center,
        FontSize = ConfigManager.Instance.PopupDictionaryTabFontSize,
        Padding = new Thickness(5, 3, 5, 3),
        Height = double.NaN,
        Width = double.NaN
    };

    public string? LastSelectedText { get; private set; }

    public nint WindowHandle { get; private set; }

    public LookupResult[] LastLookupResults { get; private set; } = [];

    private readonly HashSet<Dict> _dictsWithResults;

    private Dict? _filteredDict;

    public bool UnavoidableMouseEnter { get; private set; } // = false;

    private string? _lastLookedUpText;

    public bool MiningMode { get; private set; }

    private ScrollViewer? _popupListViewScrollViewer;

    public ContextMenu DefinitionsTextBoxContextMenu { get; } = new();

    public int PopupIndex { get; }

    private CancellationTokenSource? _duplicateCheckCancellationTokenSource;
    private readonly ObservableCollection<Button> _dictTypeButtons = [];

    public AtomicBool NeedToUpdateDictTypeButtons { get; } = new(false);

    public PopupWindow(int popupIndex)
    {
        InitializeComponent();
        PopupIndex = popupIndex;
        PopupWindowUtils.PopupWindows[popupIndex] = this;
        _lookupDelayTimer = new DispatcherTimer
        {
            IsEnabled = false
        };
        _lookupDelayTimer.Tick += LookupDelayTimer_Elapsed;

        _enableMiningModeTimer = new DispatcherTimer
        {
            IsEnabled = false
        };
        _enableMiningModeTimer.Tick += EnableMiningModeTimer_Elapsed;

        _dictsWithResults = new HashSet<Dict>(DictUtils.Dicts.Count);

        Init();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowHandle = new WindowInteropHelper(this).Handle;
        WinApi.SubscribeToWndProc(this);
        WinApi.SetNoRedirectionBitmapStyle(WindowHandle);
        _popupListViewScrollViewer = PopupListView.GetChildOfType<ScrollViewer>();
        Debug.Assert(_popupListViewScrollViewer is not null);
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);

        if (ConfigManager.Instance.Focusable)
        {
            WinApi.AllowActivation(WindowHandle);
        }
        else
        {
            WinApi.PreventActivation(WindowHandle);
        }
    }

    private void Init()
    {
        ConfigManager configManager = ConfigManager.Instance;
        Background = configManager.PopupBackgroundColor;
        Foreground = configManager.DefinitionsColor;
        FontFamily = configManager.PopupFont;

        SetSizeToContent(configManager.PopupDynamicWidth, configManager.PopupDynamicHeight, configManager.PopupMaxWidth, configManager.PopupMaxHeight, configManager.PopupMinWidth, configManager.PopupMinHeight);

        AddNameMenuItem.SetInputGestureText(configManager.ShowAddNameWindowKeyGesture);
        AddWordMenuItem.SetInputGestureText(configManager.ShowAddWordWindowKeyGesture);
        SearchMenuItem.SetInputGestureText(configManager.SearchWithBrowserKeyGesture);
        AnkiSearchMenuItem.SetInputGestureText(configManager.SearchWithAnkiConnectKeyGesture);

        AnkiSearchMenuItem.Visibility = CoreConfigManager.Instance.AnkiIntegration
            ? Visibility.Visible
            : Visibility.Collapsed;

        NeedToUpdateDictTypeButtons.SetTrue();
        AllDictionaryTabButton.Click += DictTypeButtonOnClick;
        _dictTypeButtons.Add(AllDictionaryTabButton);

        AddMenuItemsToEditableTextBoxContextMenu();

        DictTabButtonsItemsControl.ItemsSource = new ListCollectionView(_dictTypeButtons);
    }

    private void AddMenuItemsToEditableTextBoxContextMenu()
    {
        ConfigManager configManger = ConfigManager.Instance;

        MenuItem addNameMenuItem = new()
        {
            Name = "AddNameMenuItem",
            Header = "Add name"
        };
        addNameMenuItem.Click += AddName;
        _ = DefinitionsTextBoxContextMenu.Items.Add(addNameMenuItem);

        MenuItem addWordMenuItem = new()
        {
            Name = "AddWordMenuItem",
            Header = "Add word"
        };
        addWordMenuItem.Click += AddWord;
        _ = DefinitionsTextBoxContextMenu.Items.Add(addWordMenuItem);

        MenuItem copyMenuItem = new()
        {
            Header = "Copy",
            Command = ApplicationCommands.Copy
        };
        _ = DefinitionsTextBoxContextMenu.Items.Add(copyMenuItem);

        MenuItem cutMenuItem = new()
        {
            Header = "Cut",
            Command = ApplicationCommands.Cut
        };
        _ = DefinitionsTextBoxContextMenu.Items.Add(cutMenuItem);

        MenuItem deleteMenuItem = new()
        {
            Name = "DeleteMenuItem",
            Header = "Delete",
            InputGestureText = "Backspace"
        };
        deleteMenuItem.Click += PressBackSpace;
        _ = DefinitionsTextBoxContextMenu.Items.Add(deleteMenuItem);

        MenuItem enableEditingButton = new()
        {
            Name = "EditableMenuItem",
            Header = "Enable editing",
            InputGestureText = "Ins + Left button",
            IsCheckable = true
        };
        enableEditingButton.Click += (_, _) =>
        {
            TextBox definitionTextBox = (TextBox)DefinitionsTextBoxContextMenu.PlacementTarget;
            definitionTextBox.SetIsReadOnly(!definitionTextBox.IsReadOnly);
        };
        _ = DefinitionsTextBoxContextMenu.Items.Add(enableEditingButton);

        MenuItem searchMenuItem = new()
        {
            Name = "SearchMenuItem",
            Header = "Search"
        };

        searchMenuItem.Click += SearchWithBrowser;
        searchMenuItem.SetInputGestureText(configManger.SearchWithBrowserKeyGesture);
        _ = DefinitionsTextBoxContextMenu.Items.Add(searchMenuItem);

        if (CoreConfigManager.Instance.AnkiIntegration)
        {
            MenuItem ankiSearchMenuItem = new()
            {
                Name = "AnkiSearchMenuItem",
                Header = "Search (Anki)"
            };

            ankiSearchMenuItem.Click += SearchWithAnkiConnect;
            ankiSearchMenuItem.SetInputGestureText(configManger.SearchWithAnkiConnectKeyGesture);
            _ = DefinitionsTextBoxContextMenu.Items.Add(ankiSearchMenuItem);
        }

        DefinitionsTextBoxContextMenu.Opened += (_, _) =>
        {
            HandleContextMenuOpening();

            TextBox definitionTextBox = (TextBox)DefinitionsTextBoxContextMenu.PlacementTarget;
            enableEditingButton.IsChecked = !definitionTextBox.IsReadOnly;
            deleteMenuItem.IsEnabled = !definitionTextBox.IsReadOnly;
            addNameMenuItem.SetInputGestureText(configManger.ShowAddNameWindowKeyGesture);
            addWordMenuItem.SetInputGestureText(configManger.ShowAddWordWindowKeyGesture);
        };
    }

    private void PressBackSpace(object sender, RoutedEventArgs e)
    {
        Debug.Assert(_lastInteractedTextBox is not null);

        Debug.Assert(PresentationSource.FromVisual(_lastInteractedTextBox) is not null);

        EditingCommands.Backspace.Execute(null, _lastInteractedTextBox);
    }

    private void AddName(object sender, RoutedEventArgs e)
    {
        ShowAddNameWindow(false);
    }

    private void AddWord(object sender, RoutedEventArgs e)
    {
        ShowAddWordWindow(false);
    }

    private void ShowAddWordWindow(bool useSelectedListViewItemIfItExists)
    {
        string text;
        if (PopupListView.SelectedItem is not null && useSelectedListViewItemIfItExists)
        {
            int index = ((LookupDisplayResult)PopupListView.SelectedItem).Index;
            text = LastLookupResults[index].PrimarySpelling;
        }
        else
        {
            TextBox? lastInteractedTextBox = _lastInteractedTextBox;
            text = lastInteractedTextBox is not null && lastInteractedTextBox.SelectionLength > 0
                ? lastInteractedTextBox.SelectedText
                : LastLookupResults[_listViewItemIndex].PrimarySpelling;
        }

        WindowsUtils.ShowAddWordWindow(this, text);
    }

    private void SearchWithBrowser(object sender, RoutedEventArgs e)
    {
        SearchWithBrowser(false);
    }

    private void SearchWithBrowser(bool useSelectedListViewItemIfItExists)
    {
        WindowsUtils.SearchWithBrowser(GetSearchText(useSelectedListViewItemIfItExists));
    }

    private async void SearchWithAnkiConnect(object sender, RoutedEventArgs e)
    {
        await SearchWithAnkiConnect(false).ConfigureAwait(false);
    }

    private Task SearchWithAnkiConnect(bool useSelectedListViewItemIfItExists)
    {
        return WindowsUtils.SearchWithAnkiConnect(GetSearchText(useSelectedListViewItemIfItExists));
    }

    private string GetSearchText(bool useSelectedListViewItemIfItExists)
    {
        string text;
        if (useSelectedListViewItemIfItExists)
        {
            int listViewItemIndex = ((LookupDisplayResult)PopupListView.SelectedItem)?.Index ?? _listViewItemIndex;
            text = LastLookupResults[listViewItemIndex].PrimarySpelling;
        }
        else
        {
            TextBox? lastInteractedTextBox = _lastInteractedTextBox;
            text = lastInteractedTextBox is not null && lastInteractedTextBox.SelectionLength > 0
                ? lastInteractedTextBox.SelectedText
                : LastLookupResults[_listViewItemIndex].PrimarySpelling;
        }

        return text;
    }

    public (int Start, int Length)? GetFirstMatchAt(TextBox textBox, int charIndex)
    {
        if (Opacity is 0 || PreviousTextBox != textBox || PopupListView.Items.Count is 0
            || charIndex < _lookupStartPosition || charIndex >= textBox.Text.Length)
        {
            return null;
        }

        // Use the displayed list so dictionary filters and inflected spellings are respected.
        string match = ((LookupDisplayResult)PopupListView.Items[0]).LookupResult.MatchedText;
        return charIndex - _lookupStartPosition < match.Length
            && textBox.Text.AsSpan(_lookupStartPosition).StartsWith(match, StringComparison.Ordinal)
            ? (_lookupStartPosition, match.Length)
            : null;
    }

    public async Task LookupOnCharPosition(TextBox textBox, int charPosition, bool enableMiningMode, bool mayNeedCoordinateConversion, bool verticalText)
    {
        string textBoxText = textBox.Text;
        charPosition = JapaneseUtils.GetLookupStartPosition(textBoxText, charPosition);
        _lookupStartPosition = charPosition;

        ConfigManager configManager = ConfigManager.Instance;
        if (configManager is { AlwaysShowBacklog: true, MaxBacklogCapacity: not 0 }
            || (!configManager.SteppedBacklogWithMouseWheel && textBox.Foreground == configManager.MainWindowBacklogTextColor))
        {
            (_currentSourceText, CurrentSourceTextCharPosition) = BacklogUtils.GetSourceTextFromIndexPosition(textBoxText, charPosition);
        }
        else
        {
            _currentSourceText = textBoxText;
            CurrentSourceTextCharPosition = charPosition;
        }

        MainWindow mainWindow = MainWindow.Instance;
        bool isFirstPopupWindow = PopupIndex is 0;
        if (isFirstPopupWindow ? configManager.DisableLookupsForNonJapaneseCharsInMainWindow : configManager.DisableLookupsForNonJapaneseCharsInPopups)
        {
            char firstChar = textBoxText[charPosition];
            Debug.Assert(!char.IsHighSurrogate(firstChar) || textBoxText.Length - charPosition > 1);
            if (char.IsHighSurrogate(firstChar)
                ? !JapaneseUtils.ContainsJapaneseCharacters(textBoxText.AsSpan(charPosition, 2))
                : !JapaneseUtils.ContainsJapaneseCharacters(firstChar))
            {
                if (isFirstPopupWindow)
                {
                    if (configManager.AutoPauseOrResumeMpvOnHoverChange)
                    {
                        mainWindow.MouseEnterDueToFirstPopupHide = mainWindow.IsMouseWithinWindowBounds();
                    }

                    HidePopup();
                    mainWindow.ChangeVisibility();
                }
                else
                {
                    HidePopup();
                }

                return;
            }
        }

        ReadOnlySpan<char> searchSpan = textBoxText;
        int maxSearchLength = configManager.MaxSearchLength > DictUtils.MaxSearchKeyLength && DictUtils.MaxSearchKeyLength > 0
            ? DictUtils.MaxSearchKeyLength
            : configManager.MaxSearchLength;

        if (textBoxText.Length - charPosition > maxSearchLength)
        {
            int newLength = charPosition + maxSearchLength;
            if (char.IsHighSurrogate(textBoxText[newLength - 1]))
            {
                --newLength;
            }

            searchSpan = searchSpan[..newLength];
        }

        int endPosition = JapaneseUtils.FindExpressionBoundary(searchSpan, charPosition);
        ReadOnlySpan<char> spanToLookup = searchSpan[charPosition..endPosition];

        if (spanToLookup.IsEmpty || TextUtils.StartsWithWhiteSpace(spanToLookup))
        {
            if (isFirstPopupWindow)
            {
                if (configManager.AutoPauseOrResumeMpvOnHoverChange)
                {
                    mainWindow.MouseEnterDueToFirstPopupHide = mainWindow.IsMouseWithinWindowBounds();
                }

                HidePopup();
                mainWindow.ChangeVisibility();
            }
            else
            {
                HidePopup();
            }

            return;
        }

        if (spanToLookup.SequenceEqual(_lastLookedUpText) && Opacity is not 0 && MiningMode == enableMiningMode)
        {
            UpdatePositionAndBringToFront(mayNeedCoordinateConversion, verticalText);
            return;
        }

        string textToLookUp = new(spanToLookup);
        _lastLookedUpText = textToLookUp;

        LookupResult[]? lookupResults = LookupUtils.LookupText(textToLookUp);
        if (lookupResults is not null && lookupResults.Length > 0)
        {
            PreviousTextBox = textBox;
            LookupResult firstLookupResult = lookupResults[0];
            LastSelectedText = firstLookupResult.MatchedText;

            _lookupDelayTimer.Stop();
            _lastCharPosition = -1;

            StatsUtils.IncrementStat(StatType.NumberOfLookups);
            if (CoreConfigManager.Instance.TrackTermLookupCounts)
            {
                StatsUtils.IncrementTermLookupCount(firstLookupResult.DeconjugatedMatchedText ?? firstLookupResult.MatchedText);
            }

            if (configManager.HighlightLongestMatch)
            {
                Debug.Assert(isFirstPopupWindow || PopupWindowUtils.PopupWindows[PopupIndex - 1] is not null);
                WinApi.ActivateWindow(isFirstPopupWindow
                    ? mainWindow.WindowHandle
                    // ReSharper disable once NullableWarningSuppressionIsUsed
                    : PopupWindowUtils.PopupWindows[PopupIndex - 1]!.WindowHandle);

                _ = textBox.Focus();
                textBox.Select(charPosition, firstLookupResult.MatchedText.Length);
            }

            LastLookupResults = lookupResults;

            if (enableMiningMode)
            {
                EnableMiningMode();
                DisplayResults();

                if (configManager.AutoHidePopupIfMouseIsNotOverIt)
                {
                    mainWindow.SetPopupAutoHideTimer();
                }
            }

            else
            {
                DisplayResults();
                if (configManager.AutoEnableMiningModeForMouseMove)
                {
                    Debug.Assert(configManager.AutoEnableMiningModeForMouseMoveDelayInMilliseconds > 0);
                    _enableMiningModeTimer.Interval = TimeSpan.FromMilliseconds(configManager.AutoEnableMiningModeForMouseMoveDelayInMilliseconds);
                    _enableMiningModeTimer.IsEnabled = true;
                }
            }

            _firstVisibleListViewItemIndex = GetFirstVisibleListViewItemIndex();
            _listViewItemIndex = _firstVisibleListViewItemIndex;

            UpdatePosition(mayNeedCoordinateConversion, verticalText);

            Opacity = 1d;

            if (configManager.Focusable
                && (enableMiningMode || configManager.PopupFocusOnLookup))
            {
                if (configManager.RestoreFocusToPreviouslyActiveWindow && isFirstPopupWindow)
                {
                    nint previousWindowHandle = WinApi.GetActiveWindowHandle();
                    if (previousWindowHandle != mainWindow.WindowHandle && previousWindowHandle != WindowHandle)
                    {
                        WindowsUtils.LastActiveWindowHandle = previousWindowHandle;
                    }
                }

                if (!Activate())
                {
                    WinApi.StealFocus(WindowHandle);
                }
            }

            _ = Focus();

            WinApi.BringToFront(WindowHandle);

            if (configManager.AutoPlayAudio)
            {
                await PlayAudio(false).ConfigureAwait(false);
            }
        }
        else
        {
            if (isFirstPopupWindow)
            {
                if (configManager.AutoPauseOrResumeMpvOnHoverChange)
                {
                    mainWindow.MouseEnterDueToFirstPopupHide = mainWindow.IsMouseWithinWindowBounds();
                }

                HidePopup();
                mainWindow.ChangeVisibility();
            }
            else
            {
                HidePopup();
            }
        }
    }

    public Task LookupOnMouseMoveOrClick(TextBox textBox, bool enableMiningMode)
    {
        int charPosition = textBox.GetCharacterIndexFromPoint(Mouse.GetPosition(textBox), false);
        if (charPosition < 0)
        {
            if (PopupIndex is 0)
            {
                if (ConfigManager.Instance.AutoPauseOrResumeMpvOnHoverChange)
                {
                    MainWindow.Instance.MouseEnterDueToFirstPopupHide = MainWindow.Instance.IsMouseWithinWindowBounds();
                }

                HidePopup();
                MainWindow.Instance.ChangeVisibility();
            }
            else
            {
                HidePopup();
            }

            return Task.CompletedTask;
        }

        return LookupOnCharPosition(textBox, charPosition, enableMiningMode, false, false);
    }

    public Task LookupOnSelect(TextBox textBox)
    {
        _lookupStartPosition = textBox.SelectionStart;
        ConfigManager configManager = ConfigManager.Instance;
        if (configManager is { AlwaysShowBacklog: true, MaxBacklogCapacity: not 0 }
            || (!configManager.SteppedBacklogWithMouseWheel && textBox.Foreground == configManager.MainWindowBacklogTextColor))
        {
            (_currentSourceText, CurrentSourceTextCharPosition) = BacklogUtils.GetSourceTextFromIndexPosition(textBox.Text, textBox.SelectionStart);
        }
        else
        {
            _currentSourceText = textBox.Text;
            CurrentSourceTextCharPosition = textBox.SelectionStart;
        }

        MainWindow mainWindow = MainWindow.Instance;
        string selectedText = textBox.SelectedText;
        if (string.IsNullOrEmpty(selectedText) || TextUtils.StartsWithWhiteSpace(selectedText))
        {
            if (PopupIndex is 0)
            {
                if (configManager.AutoPauseOrResumeMpvOnHoverChange)
                {
                    mainWindow.MouseEnterDueToFirstPopupHide = mainWindow.IsMouseWithinWindowBounds();
                }

                HidePopup();
                mainWindow.ChangeVisibility();
            }
            else
            {
                HidePopup();
            }

            return Task.CompletedTask;
        }

        if (selectedText == _lastLookedUpText && Opacity is not 0 && MiningMode)
        {
            UpdatePositionAndBringToFront(false, false);
            return Task.CompletedTask;
        }

        _lastLookedUpText = selectedText;

        LookupResult[]? lookupResults = LookupUtils.LookupText(selectedText);

        if (lookupResults is not null && lookupResults.Length > 0)
        {
            PreviousTextBox = textBox;
            LookupResult firstLookupResult = lookupResults[0];
            LastSelectedText = firstLookupResult.MatchedText;
            LastLookupResults = lookupResults;

            _lookupDelayTimer.Stop();
            _lastCharPosition = -1;

            StatsUtils.IncrementStat(StatType.NumberOfLookups);
            if (CoreConfigManager.Instance.TrackTermLookupCounts)
            {
                StatsUtils.IncrementTermLookupCount(firstLookupResult.DeconjugatedMatchedText ?? firstLookupResult.MatchedText);
            }

            EnableMiningMode();
            DisplayResults();

            if (configManager.AutoHidePopupIfMouseIsNotOverIt)
            {
                mainWindow.SetPopupAutoHideTimer();
            }

            _firstVisibleListViewItemIndex = GetFirstVisibleListViewItemIndex();
            _listViewItemIndex = _firstVisibleListViewItemIndex;

            UpdatePosition(false, false);

            Opacity = 1d;

            _ = textBox.Focus();

            if (configManager.Focusable)
            {
                if (configManager.RestoreFocusToPreviouslyActiveWindow && PopupIndex is 0)
                {
                    nint previousWindowHandle = WinApi.GetActiveWindowHandle();
                    if (previousWindowHandle != mainWindow.WindowHandle && previousWindowHandle != WindowHandle)
                    {
                        WindowsUtils.LastActiveWindowHandle = previousWindowHandle;
                    }
                }

                if (!Activate())
                {
                    WinApi.StealFocus(WindowHandle);
                }
            }

            _ = Focus();

            WinApi.BringToFront(WindowHandle);

            if (configManager.AutoPlayAudio)
            {
                return PlayAudio(false);
            }
        }
        else
        {
            if (PopupIndex is 0)
            {
                if (configManager.AutoPauseOrResumeMpvOnHoverChange)
                {
                    mainWindow.MouseEnterDueToFirstPopupHide = mainWindow.IsMouseWithinWindowBounds();
                }

                HidePopup();
                mainWindow.ChangeVisibility();
            }
            else
            {
                HidePopup();
            }
        }

        return Task.CompletedTask;
    }

    public Task HandleDelayedLookup(TextBox textBox, bool enableMiningMode, int charPosition)
    {
        if (charPosition < 0)
        {
            if (PopupIndex is 0)
            {
                if (ConfigManager.Instance.AutoPauseOrResumeMpvOnHoverChange)
                {
                    MainWindow.Instance.MouseEnterDueToFirstPopupHide = MainWindow.Instance.IsMouseWithinWindowBounds();
                }

                HidePopup();
                MainWindow.Instance.ChangeVisibility();
            }
            else
            {
                HidePopup();
            }

            return Task.CompletedTask;
        }

        return LookupOnCharPosition(textBox, charPosition, enableMiningMode, false, false);
    }

    private Point GetPopupPosition(Point cursorPosition, bool verticalText)
    {
        double mouseX = cursorPosition.X;
        double mouseY = cursorPosition.Y;

        ConfigManager configManager = ConfigManager.Instance;

        DpiScale dpi = WindowsUtils.Dpi;
        double dpiAwareXOffset = verticalText ? WindowsUtils.DpiAwareXOffsetForVerticalText : WindowsUtils.DpiAwareXOffset;
        double dpiAwareYOffset = verticalText ? WindowsUtils.DpiAwareYOffsetForVerticalText : WindowsUtils.DpiAwareYOffset;
        Rectangle screenBounds = WindowsUtils.ActiveScreen.Bounds;

        double currentWidth = ActualWidth * dpi.DpiScaleX;
        double currentHeight = ActualHeight * dpi.DpiScaleY;

        bool positionPopupLeftOfCursor = verticalText ? configManager.PositionPopupLeftOfCursorForVerticalText : configManager.PositionPopupLeftOfCursor;
        double newLeft = positionPopupLeftOfCursor
            ? mouseX - (currentWidth + dpiAwareXOffset)
            : mouseX + dpiAwareXOffset;

        bool positionPopupAboveCursor = verticalText ? configManager.PositionPopupAboveCursorForVerticalText : configManager.PositionPopupAboveCursor;
        double newTop = positionPopupAboveCursor
            ? mouseY - (currentHeight + dpiAwareYOffset)
            : mouseY + dpiAwareYOffset;

        bool popupFlipX = verticalText ? configManager.PopupFlipXForVerticalText : configManager.PopupFlipX;
        if (popupFlipX)
        {
            if (positionPopupLeftOfCursor && newLeft < screenBounds.Left)
            {
                newLeft = mouseX + dpiAwareXOffset;
            }
            else if (!positionPopupLeftOfCursor && newLeft + currentWidth > screenBounds.Right)
            {
                newLeft = mouseX - (currentWidth + dpiAwareXOffset);
            }
        }

        newLeft = Math.Max(screenBounds.Left, Math.Min(newLeft, screenBounds.Right - currentWidth));

        bool popupFlipY = verticalText ? configManager.PopupFlipYForVerticalText : configManager.PopupFlipY;
        if (popupFlipY)
        {
            if (positionPopupAboveCursor && newTop < screenBounds.Top)
            {
                newTop = mouseY + dpiAwareYOffset;
            }
            else if (!positionPopupAboveCursor && newTop + currentHeight > screenBounds.Bottom)
            {
                newTop = mouseY - (currentHeight + dpiAwareYOffset);
            }
        }

        newTop = Math.Max(screenBounds.Top, Math.Min(newTop, screenBounds.Bottom - currentHeight));

        UnavoidableMouseEnter = mouseX >= newLeft
            && mouseX <= newLeft + currentWidth
            && mouseY >= newTop
            && mouseY <= newTop + currentHeight;

        return new Point(newLeft, newTop);
    }

    private void UpdatePosition(Point cursorPosition, bool verticalText)
    {
        Point position = GetPopupPosition(cursorPosition, verticalText);
        WinApi.MoveWindowToPosition(WindowHandle, position.X, position.Y);
    }

    private void UpdatePositionAndBringToFront(Point cursorPosition, bool verticalText)
    {
        Point position = GetPopupPosition(cursorPosition, verticalText);
        WinApi.MoveWindowToPositionAndBringToFront(WindowHandle, position.X, position.Y);
    }

    private void UpdatePosition(bool mayNeedCoordinateConversion, bool verticalText)
    {
        if (ConfigManager.Instance.FixedPopupPositioning && PopupIndex is 0)
        {
            ConfigManager configManager = ConfigManager.Instance;
            UpdatePositionToFixedPosition(WindowsUtils.GetMousePosition(new Point(configManager.FixedPopupXPosition, configManager.FixedPopupYPosition), mayNeedCoordinateConversion));
        }

        else
        {
            UpdatePosition(WindowsUtils.GetMousePosition(mayNeedCoordinateConversion), verticalText);
        }
    }

    private void UpdatePositionAndBringToFront(bool mayNeedCoordinateConversion, bool verticalText)
    {
        if (ConfigManager.Instance.FixedPopupPositioning && PopupIndex is 0)
        {
            ConfigManager configManager = ConfigManager.Instance;
            UpdatePositionToFixedPositionAndBringToFront(WindowsUtils.GetMousePosition(new Point(configManager.FixedPopupXPosition, configManager.FixedPopupYPosition), mayNeedCoordinateConversion));
        }
        else
        {
            UpdatePositionAndBringToFront(WindowsUtils.GetMousePosition(mayNeedCoordinateConversion), verticalText);
        }
    }

    private Point GetFixedPopupPosition(Point fixedPosition)
    {
        Screen activeScreen = WindowsUtils.ActiveScreen;
        ConfigManager configManager = ConfigManager.Instance;

        double x = fixedPosition.X;
        if (configManager.FixedPopupRightPositioning)
        {
            double currentWidth = ActualWidth * WindowsUtils.Dpi.DpiScaleX;
            if (x is 0)
            {
                x = (activeScreen.Bounds.Left + activeScreen.Bounds.Right + currentWidth) / 2;
            }
            else if (x is -1)
            {
                x = activeScreen.WorkingArea.Right;
            }
            else if (x is -2)
            {
                x = activeScreen.Bounds.Right;
            }

            x = Math.Max(fixedPosition.X is -1 ? activeScreen.WorkingArea.Left : activeScreen.Bounds.Left, x - currentWidth);
        }

        double y = fixedPosition.Y;
        if (configManager.FixedPopupBottomPositioning)
        {
            double currentHeight = ActualHeight * WindowsUtils.Dpi.DpiScaleY;
            if (y is -2)
            {
                y = activeScreen.Bounds.Bottom;
            }
            else if (y is -1)
            {
                y = activeScreen.WorkingArea.Bottom;
            }
            else if (y is 0)
            {
                y = (activeScreen.Bounds.Top + activeScreen.Bounds.Bottom + currentHeight) / 2;
            }

            y = Math.Max(fixedPosition.Y is -1 ? activeScreen.WorkingArea.Top : activeScreen.Bounds.Top, y - currentHeight);
        }

        return new Point(x, y);
    }

    private void UpdatePositionToFixedPosition(Point fixedPosition)
    {
        Point position = GetFixedPopupPosition(fixedPosition);
        WinApi.MoveWindowToPosition(WindowHandle, position.X, position.Y);
    }

    private void UpdatePositionToFixedPositionAndBringToFront(Point fixedPosition)
    {
        Point position = GetFixedPopupPosition(fixedPosition);
        WinApi.MoveWindowToPositionAndBringToFront(WindowHandle, position.X, position.Y);
    }

    private void DisplayResults()
    {
        ConfigManager configManager = ConfigManager.Instance;
        CoreConfigManager coreConfigManager = CoreConfigManager.Instance;
        _dictsWithResults.Clear();

        if (PopupListView.Items.Filter != PopupWindowUtils.NoAllDictFilter)
        {
            PopupListView.Items.Filter = PopupWindowUtils.NoAllDictFilter;
        }

        int resultCount;
        bool checkForDuplicateCards;

        ReadOnlySpan<LookupResult> lastLookupResultsSpan = LastLookupResults;
        if (MiningMode)
        {
            resultCount = lastLookupResultsSpan.Length;
            checkForDuplicateCards = coreConfigManager is { CheckForDuplicateCards: true, AnkiIntegration: true } && !configManager.MineToFileInsteadOfAnki;
        }
        else
        {
            resultCount = Math.Min(lastLookupResultsSpan.Length, configManager.MaxNumResultsNotInMiningMode);
            checkForDuplicateCards = coreConfigManager is { DuplicateCheckIndependentOfMiningMode: true, CheckForDuplicateCards: true, AnkiIntegration: true } && !configManager.MineToFileInsteadOfAnki;
        }

        LookupDisplayResult[] popupItemSource = new LookupDisplayResult[resultCount];

        for (int i = 0; i < resultCount; i++)
        {
            LookupResult lookupResult = lastLookupResultsSpan[i];

            _ = _dictsWithResults.Add(lookupResult.Dict);

            popupItemSource[i] = new LookupDisplayResult(this, lookupResult, i, resultCount - 1 > i);
        }

        // Avoid keeping closed popups alive in WPF's default-view cache.
        PopupListView.ItemsSource = new ListCollectionView(popupItemSource);

        if (checkForDuplicateCards)
        {
            CancellationTokenSource? duplicateCheckCancellationTokenSource = _duplicateCheckCancellationTokenSource;
            _duplicateCheckCancellationTokenSource = new CancellationTokenSource();

            if (duplicateCheckCancellationTokenSource is not null)
            {
                duplicateCheckCancellationTokenSource.Cancel();
                duplicateCheckCancellationTokenSource.Dispose();
            }

            CheckResultForDuplicates(popupItemSource, _duplicateCheckCancellationTokenSource.Token).SafeFireAndForget("Unexpected error while checking results for duplicates");
        }

        UpdateDictTypeButtons();

        UpdateLayout();
    }

    public void AddEventHandlersToTextBox(TextBox textBox)
    {
        textBox.PreviewMouseUp += TextBox_PreviewMouseUp;
        textBox.MouseMove += TextBox_MouseMove;
        textBox.LostFocus += Unselect;
        textBox.PreviewMouseRightButtonUp += TextBox_PreviewMouseRightButtonUp;
        textBox.MouseLeave += OnMouseLeave;
        textBox.PreviewMouseLeftButtonDown += TextBox_PreviewMouseLeftButtonDown;
    }

    public void AddEventHandlersToDefinitionsTextBox(TextBox textBox)
    {
        textBox.PreviewMouseUp += TextBox_PreviewMouseUp;
        textBox.MouseMove += TextBox_MouseMove;
        textBox.LostFocus += Unselect;
        textBox.PreviewMouseRightButtonUp += TextBox_PreviewMouseRightButtonUp;
        textBox.MouseLeave += OnMouseLeave;
        textBox.PreviewMouseLeftButtonDown += DefinitionsTextBox_PreviewMouseLeftButtonDown;
    }

    public void AddEventHandlersToPrimarySpellingTextBox(FrameworkElement textBox)
    {
        textBox.PreviewMouseUp += PrimarySpellingTextBox_PreviewMouseUp;
        textBox.MouseMove += TextBox_MouseMove;
        textBox.LostFocus += Unselect;
        textBox.PreviewMouseRightButtonUp += TextBox_PreviewMouseRightButtonUp;
        textBox.MouseLeave += OnMouseLeave;
        textBox.PreviewMouseLeftButtonDown += TextBox_PreviewMouseLeftButtonDown;
    }

    private async Task CheckResultForDuplicates(LookupDisplayResult[] lookupDisplayResults, CancellationToken cancellationToken)
    {
        LookupResult[] lastLookupResults = LastLookupResults;

        Debug.Assert(MiningMode
            ? LastLookupResults.Length == lookupDisplayResults.Length
            : LastLookupResults.Length >= lookupDisplayResults.Length);

        bool[]? duplicateCard = await MiningUtils.CheckDuplicates(lastLookupResults, lookupDisplayResults.Length, _currentSourceText, CurrentSourceTextCharPosition, cancellationToken).ConfigureAwait(true);
        if (duplicateCard is not null && !cancellationToken.IsCancellationRequested)
        {
            Debug.Assert(lookupDisplayResults.Length == duplicateCard.Length);
            for (int i = 0; i < duplicateCard.Length; i++)
            {
                if (duplicateCard[i])
                {
                    LookupDisplayResult item = lookupDisplayResults[i];
                    item.IsDuplicate = true;

                    ListViewItem? container = (ListViewItem?)PopupListView.ItemContainerGenerator.ContainerFromItem(item);
                    Button? miningButton = container?.GetChildByName<Button>("MiningButton");
                    if (miningButton is not null)
                    {
                        miningButton.Foreground = Brushes.OrangeRed;
                        miningButton.ToolTip = "Duplicate note";
                    }
                }
            }
        }
    }

    private int GetFirstVisibleListViewItemIndex()
    {
        ItemContainerGenerator generator = PopupListView.ItemContainerGenerator;
        ReadOnlyCollection<object> items = generator.Items;
        for (int i = 0; i < items.Count; i++)
        {
            if (generator.ContainerFromIndex(i) is ListViewItem)
            {
                return ((LookupDisplayResult)items[i]).Index;
            }
        }
        return 0;
    }

    public void ListViewItem_MouseEnter(object sender, MouseEventArgs e)
    {
        StackPanel stackPanel = (StackPanel)sender;
        if (PopupContextMenu.IsVisible
            || DefinitionsTextBoxContextMenu.IsVisible
            || TitleBarContextMenu.IsVisible
            || DictTabButtonsItemsControlContextMenu.IsVisible)
        {
            _listViewItemIndexAfterContextMenuIsClosed = PopupWindowUtils.GetIndexOfListViewItemFromStackPanel(stackPanel);
        }
        else
        {
            _listViewItemIndex = PopupWindowUtils.GetIndexOfListViewItemFromStackPanel(stackPanel);
            LastSelectedText = LastLookupResults[_listViewItemIndex].PrimarySpelling;
        }
    }

    // ReSharper disable once MemberCanBeMadeStatic.Local
    private void Unselect(object sender, RoutedEventArgs e)
    {
        WindowsUtils.Unselect((TextBox)sender);
    }

    private void TextBox_PreviewMouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        AddNameMenuItem.IsEnabled = DictUtils.SingleDictTypeDicts[DictType.CustomNameDictionary].Ready && DictUtils.SingleDictTypeDicts[DictType.ProfileCustomNameDictionary].Ready;
        AddWordMenuItem.IsEnabled = DictUtils.SingleDictTypeDicts[DictType.CustomWordDictionary].Ready && DictUtils.SingleDictTypeDicts[DictType.ProfileCustomWordDictionary].Ready;
        _lastInteractedTextBox = (TextBox)sender;
        LastSelectedText = _lastInteractedTextBox.SelectedText;
    }

    private void TextBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _lastInteractedTextBox = (TextBox)sender;
    }

    private void DefinitionsTextBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        TextBox definitionsTextBox = (TextBox)sender;
        _lastInteractedTextBox = definitionsTextBox;

        if (!Keyboard.IsKeyDown(Key.Insert))
        {
            return;
        }

        definitionsTextBox.SetIsReadOnly(!definitionsTextBox.IsReadOnly);
    }

    private Task HandleTextBoxMouseMove(TextBox textBox, MouseEventArgs e)
    {
        if (!MiningMode)
        {
            return Task.CompletedTask;
        }

        ConfigManager configManager = ConfigManager.Instance;
        if (configManager.InactiveLookupMode
            || configManager.LookupOnSelectOnly
            || configManager.LookupOnMouseClickOnly
            || e.LeftButton is MouseButtonState.Pressed
            || PopupContextMenu.IsVisible
            || DefinitionsTextBoxContextMenu.IsVisible
            || TitleBarContextMenu.IsVisible
            || DictTabButtonsItemsControlContextMenu.IsVisible
            || ReadingSelectionWindow.IsItVisible()
            || MiningSelectionWindow.IsItVisible()
            || (configManager.RequireLookupKeyPress
                && !configManager.LookupKeyKeyGesture.IsPressed()))
        {
            return Task.CompletedTask;
        }

        if (configManager.DisableLookupsForNonJapaneseCharsInPopups && !JapaneseUtils.ContainsJapaneseCharacters(textBox.Text))
        {
            if (configManager.HighlightLongestMatch)
            {
                WindowsUtils.Unselect(PopupWindowUtils.PopupWindows[PopupIndex + 1]?.PreviousTextBox);
            }

            return Task.CompletedTask;
        }

        PopupWindow? childPopupWindow = PopupWindowUtils.PopupWindows[PopupIndex + 1];
        if (childPopupWindow?.MiningMode ?? false)
        {
            return Task.CompletedTask;
        }

        _lastInteractedTextBox = textBox;
        if (configManager.PopupLookupDelay is 0)
        {
            if (childPopupWindow is null)
            {
                childPopupWindow = new PopupWindow(PopupIndex + 1)
                {
                    Owner = this
                };

                childPopupWindow.Show();

                PopupWindowUtils.PopupWindows[PopupIndex + 1] = childPopupWindow;
            }

            return childPopupWindow.LookupOnMouseMoveOrClick(textBox, false);
        }

        InitDelayedLookup(textBox, childPopupWindow);
        return Task.CompletedTask;
    }

    private void InitDelayedLookup(TextBox textBox, PopupWindow? childPopupWindow)
    {
        int charPosition = textBox.GetCharacterIndexFromPoint(Mouse.GetPosition(textBox), false);
        if (charPosition < 0)
        {
            _lookupDelayTimer.IsEnabled = false;
            _lastCharPosition = charPosition;
            childPopupWindow?.HidePopup();
            return;
        }

        charPosition = JapaneseUtils.GetLookupStartPosition(textBox.Text, charPosition);
        if (charPosition != _lastCharPosition)
        {
            _lookupDelayTimer.IsEnabled = false;
            _lastCharPosition = charPosition;
            _lookupDelayTimer.Interval = TimeSpan.FromMilliseconds(ConfigManager.Instance.PopupLookupDelay);
            _lookupDelayTimer.IsEnabled = true;
        }
        else if (!_lookupDelayTimer.IsEnabled
            && (childPopupWindow is null || childPopupWindow.Opacity is 0))
        {
            _lookupDelayTimer.Interval = TimeSpan.FromMilliseconds(ConfigManager.Instance.PopupLookupDelay);
            _lookupDelayTimer.IsEnabled = true;
        }
    }

    private void LookupDelayTimer_Elapsed(object? sender, EventArgs e)
    {
        _lookupDelayTimer.Stop();
        if (_lastInteractedTextBox is not null)
        {
            HandleDelayedLookup();
        }
    }

    private void EnableMiningModeTimer_Elapsed(object? sender, EventArgs e)
    {
        _enableMiningModeTimer.Stop();
        HandleMiningModeKeyGesture();
    }

    private void HandleDelayedLookup()
    {
        if (WindowState is WindowState.Minimized
            || PopupContextMenu.IsVisible
            || (_lastInteractedTextBox?.ContextMenu?.IsVisible ?? false)
            || TitleBarContextMenu.IsVisible)
        {
            return;
        }

        Debug.Assert(_lastInteractedTextBox is not null);

        int charPosition = _lastInteractedTextBox.GetCharacterIndexFromPoint(Mouse.GetPosition(_lastInteractedTextBox), false);
        if (charPosition < 0)
        {
            _lastCharPosition = charPosition;
            return;
        }

        charPosition = JapaneseUtils.GetLookupStartPosition(_lastInteractedTextBox.Text, charPosition);
        if (charPosition == _lastCharPosition)
        {
            PopupWindow? childPopupWindow = PopupWindowUtils.PopupWindows[PopupIndex + 1];
            if (childPopupWindow is null)
            {
                childPopupWindow = new PopupWindow(PopupIndex + 1)
                {
                    Owner = this
                };

                childPopupWindow.Show();

                PopupWindowUtils.PopupWindows[PopupIndex + 1] = childPopupWindow;
            }

            childPopupWindow.HandleDelayedLookup(_lastInteractedTextBox, false, _lastCharPosition).SafeFireAndForget("LookupOnMouseMoveOrClick failed unexpectedly");
        }
        else
        {
            _lastCharPosition = charPosition;
        }
    }

    // ReSharper disable once AsyncVoidMethod
    private async void TextBox_MouseMove(object sender, MouseEventArgs e)
    {
        if (PopupIndex < PopupWindowUtils.MaxPopupWindowsIndex)
        {
            await HandleTextBoxMouseMove((TextBox)sender, e).ConfigureAwait(false);
        }
    }

    // ReSharper disable once AsyncVoidMethod
    public async void AudioButton_Click(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton is not MouseButton.Right)
        {
            await HandleAudioButtonClick(false).ConfigureAwait(false);
        }
    }

    private Task HandleAudioButtonClick(bool useSelectedListViewItemIfItExists)
    {
        if (LastLookupResults.Length is 0)
        {
            return Task.CompletedTask;
        }

        LookupDisplayResult? selectedItem = useSelectedListViewItemIfItExists
            ? (LookupDisplayResult?)PopupListView.SelectedItem
            : null;
        int listViewItemIndex = selectedItem?.Index ?? _listViewItemIndex;

        LookupResult lookupResult = LastLookupResults[listViewItemIndex];
        if (lookupResult.Readings is null || lookupResult.Readings.Length is 1)
        {
            return PopupWindowUtils.PlayAudio(lookupResult.PrimarySpelling, lookupResult.Readings?[0]);
        }

        Point position;
        if (useSelectedListViewItemIfItExists)
        {
            ListViewItem? popupListViewItem = selectedItem is not null
                ? (ListViewItem?)PopupListView.ItemContainerGenerator.ContainerFromItem(selectedItem)
                : GetListViewItem(listViewItemIndex);

            Debug.Assert(popupListViewItem is not null);
            Button? audioButton = popupListViewItem.GetChildByName<Button>("AudioButton");
            if (audioButton is not null)
            {
                position = audioButton.PointToScreen(default);
                position.Y += 7;
                position.X += 7;
            }
            else
            {
                position = WindowsUtils.GetMousePosition(true);
            }
        }
        else
        {
            position = WindowsUtils.GetMousePosition(false);
        }

        ReadingSelectionWindow.Show(this, lookupResult.PrimarySpelling, lookupResult.Readings, position);
        return Task.CompletedTask;
    }

    private Task HandleMining(bool minePrimarySpelling, bool useSelectedListViewItemIfItExists)
    {
        if (LastLookupResults.Length is 0 || PopupListView.Items.Count is 0)
        {
            return Task.CompletedTask;
        }

        LookupDisplayResult? selectedItem = useSelectedListViewItemIfItExists
            ? (LookupDisplayResult?)PopupListView.SelectedItem
            : null;

        int listViewItemIndex = selectedItem?.Index ?? _listViewItemIndex;

        LookupResult[] lookupResults = LastLookupResults;
        LookupResult lookupResult = lookupResults[listViewItemIndex];
        string currentSourceText = _currentSourceText;
        int currentSourceTextCharPosition = CurrentSourceTextCharPosition;

        if (minePrimarySpelling
            || lookupResult.Readings is null
            || DictUtils.KanjiDictTypes.Contains(lookupResult.Dict.Type))
        {
            TextBox? definitionsTextBox = GetDefinitionTextBox(listViewItemIndex);
            string? formattedDefinitions = null;
            if (definitionsTextBox is not null)
            {
                formattedDefinitions = definitionsTextBox.Text;
            }

            string? selectedDefinitions = PopupWindowUtils.GetSelectedDefinitions(definitionsTextBox);

            ConfigManager configManager = ConfigManager.Instance;
            if (PopupIndex is 0)
            {
                if (configManager.AutoPauseOrResumeMpvOnHoverChange)
                {
                    MainWindow.Instance.MouseEnterDueToFirstPopupHide = MainWindow.Instance.IsMouseWithinWindowBounds();
                }

                HidePopup();
                MainWindow.Instance.ChangeVisibility();
            }
            else
            {
                HidePopup();
            }

            return configManager.MineToFileInsteadOfAnki
                ? MiningUtils.MineToFile(lookupResults, listViewItemIndex, currentSourceText, formattedDefinitions, selectedDefinitions, currentSourceTextCharPosition, lookupResult.PrimarySpelling)
                : AnkiConnectUtils.Mine(lookupResults, listViewItemIndex, currentSourceText, formattedDefinitions, selectedDefinitions, currentSourceTextCharPosition, lookupResult.PrimarySpelling);
        }

        Point position;
        if (useSelectedListViewItemIfItExists)
        {
            ListViewItem? popupListViewItem = selectedItem is not null
                ? (ListViewItem?)PopupListView.ItemContainerGenerator.ContainerFromItem(selectedItem)
                : GetListViewItem(listViewItemIndex);

            Debug.Assert(popupListViewItem is not null);
            Button? miningButton = popupListViewItem.GetChildByName<Button>("MiningButton");
            if (miningButton is not null)
            {
                position = miningButton.PointToScreen(default);
                position.Y += 5;
                position.X += 7;
            }
            else
            {
                position = WindowsUtils.GetMousePosition(true);
            }
        }
        else
        {
            position = WindowsUtils.GetMousePosition(false);
        }

        MiningSelectionWindow.Show(this, lookupResults, listViewItemIndex, currentSourceText, currentSourceTextCharPosition, position);
        return Task.CompletedTask;
    }

    // ReSharper disable once AsyncVoidMethod
    public async void MiningButton_PreviewMouseUp(object sender, MouseButtonEventArgs e)
    {
        ConfigManager configManager = ConfigManager.Instance;
        bool minePrimarySpelling = e.ChangedButton == configManager.MinePrimarySpellingMouseButton;
        if (!MiningMode
            || (!minePrimarySpelling && e.ChangedButton != configManager.MineMouseButton))
        {
            return;
        }

        await HandleMining(minePrimarySpelling, false).ConfigureAwait(false);
    }

    private void ShowAddNameWindow(bool useSelectedListViewItemIfItExists)
    {
        string text;
        string reading = "";

        bool useSelectedItem = useSelectedListViewItemIfItExists && PopupListView.SelectedItem is not null;
        if (useSelectedItem
            || _lastInteractedTextBox is null
            || _lastInteractedTextBox.SelectionLength is 0)
        {
            int listViewItemIndex;
            if (useSelectedItem)
            {
                LookupDisplayResult? lookupDisplayResult = (LookupDisplayResult?)PopupListView.SelectedItem;
                Debug.Assert(lookupDisplayResult is not null);
                listViewItemIndex = lookupDisplayResult.Index;
            }
            else
            {
                listViewItemIndex = _listViewItemIndex;
            }

            LookupResult lookupResult = LastLookupResults[listViewItemIndex];

            text = lookupResult.PrimarySpelling;
            string[]? readings = lookupResult.Readings;
            reading = readings?.Length is 1
                ? readings[0]
                : "";
        }
        else
        {
            text = _lastInteractedTextBox.SelectedText;
            PopupWindow? childPopupWindow = PopupWindowUtils.PopupWindows[PopupIndex + 1];
            if (childPopupWindow is not null && text == childPopupWindow.LastSelectedText)
            {
                string[]? readings = childPopupWindow.LastLookupResults[0].Readings;
                reading = readings?.Length is 1
                    ? readings[0]
                    : "";
            }
        }

        if (reading == text)
        {
            reading = "";
        }

        WindowsUtils.ShowAddNameWindow(this, text, reading);
    }

    // ReSharper disable once AsyncVoidMethod
    private async void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is not TextBox textBox || textBox.IsReadOnly)
        {
            e.Handled = true;
        }

        await KeyGestureUtils.HandleKeyDown(e).ConfigureAwait(false);
    }

    public Task HandleHotKey(KeyGesture keyGesture)
    {
        ConfigManager configManager = ConfigManager.Instance;
        if (keyGesture.IsEqual(configManager.DisableHotkeysKeyGesture))
        {
            MainWindow.Instance.HandleDisableHotkeysToggle();
        }

        else if (keyGesture.IsEqual(configManager.MiningModeKeyGesture))
        {
            HandleMiningModeKeyGesture();
        }

        else if (keyGesture.IsEqual(configManager.PlayAudioKeyGesture))
        {
            return PlayAudio(true);
        }

        else if (keyGesture.IsEqual(configManager.ClickAudioButtonKeyGesture))
        {
            if (MiningMode)
            {
                return HandleAudioButtonClick(true);
            }
        }

        else if (keyGesture.IsEqual(configManager.ClosePopupKeyGesture))
        {
            HandleClosePopupKeyGesture();
        }

        else if (keyGesture.IsEqual(configManager.KanjiModeKeyGesture))
        {
            return HandleLookupCategoryKeyGesture(LookupCategory.Kanji);
        }

        else if (keyGesture.IsEqual(configManager.NameModeKeyGesture))
        {
            return HandleLookupCategoryKeyGesture(LookupCategory.Name);
        }

        else if (keyGesture.IsEqual(configManager.WordModeKeyGesture))
        {
            return HandleLookupCategoryKeyGesture(LookupCategory.Word);
        }

        else if (keyGesture.IsEqual(configManager.OtherModeKeyGesture))
        {
            return HandleLookupCategoryKeyGesture(LookupCategory.Other);
        }

        else if (keyGesture.IsEqual(configManager.AllModeKeyGesture))
        {
            return HandleLookupCategoryKeyGesture(LookupCategory.All);
        }

        else if (keyGesture.IsEqual(configManager.ShowAddNameWindowKeyGesture))
        {
            HandleShowAddNameWindowKeyGesture();
        }

        else if (keyGesture.IsEqual(configManager.ShowAddWordWindowKeyGesture))
        {
            HandleShowAddWordWindowKeyGesture();
        }

        else if (keyGesture.IsEqual(configManager.SearchWithBrowserKeyGesture))
        {
            HandleSearchWithBrowserKeyGesture();
        }

        else if (keyGesture.IsEqual(configManager.SearchWithAnkiConnectKeyGesture))
        {
            return HandleSearchWithAnkiConnectKeyGesture();
        }

        else if (keyGesture.IsEqual(configManager.InactiveLookupModeKeyGesture))
        {
            configManager.InactiveLookupMode = !configManager.InactiveLookupMode;
        }

        else if (keyGesture.IsEqual(configManager.MotivationKeyGesture))
        {
            return WindowsAudioUtils.Motivate();
        }

        else if (keyGesture.IsEqual(configManager.NextDictKeyGesture))
        {
            HandleNextDictKeyGesture();
        }

        else if (keyGesture.IsEqual(configManager.PreviousDictKeyGesture))
        {
            HandlePreviousDictKeyGesture();
        }

        else if (keyGesture.IsEqual(configManager.ToggleVisibilityOfDictionaryTabsInMiningModeKeyGesture))
        {
            ToggleVisibilityOfDictTabs();
        }

        else if (keyGesture.IsEqual(configManager.ToggleMinimizedStateKeyGesture))
        {
            HandleToggleMinimizedStateKeyGesture();
        }

        else if (keyGesture.IsEqual(configManager.SelectedTextToSpeechKeyGesture))
        {
            return HandleSelectedTextToSpeechKeyGesture();
        }

        else if (keyGesture.IsEqual(configManager.SelectNextItemKeyGesture))
        {
            if (MiningMode)
            {
                WindowsUtils.SelectNextListViewItem(PopupListView);
            }
        }

        else if (keyGesture.IsEqual(configManager.SelectPreviousItemKeyGesture))
        {
            if (MiningMode)
            {
                WindowsUtils.SelectPreviousListViewItem(PopupListView);
            }
        }

        else if (keyGesture.IsEqual(configManager.ConfirmItemSelectionKeyGesture))
        {
            if (MiningMode && PopupListView.SelectedItem is not null)
            {
                return HandleMining(true, true);
            }
        }

        else if (keyGesture.IsEqual(configManager.ClickMiningButtonKeyGesture))
        {
            if (MiningMode)
            {
                return HandleMining(false, true);
            }
        }

        else if (keyGesture.IsEqual(configManager.ToggleAlwaysShowMainTextBoxCaretKeyGesture))
        {
            configManager.AlwaysShowMainTextBoxCaret = !configManager.AlwaysShowMainTextBoxCaret;
            MainWindow.Instance.MainTextBox.IsReadOnlyCaretVisible = configManager.AlwaysShowMainTextBoxCaret;
        }

        else if (keyGesture.IsEqual(configManager.LookupSelectedTextKeyGesture))
        {
            return HandleLookupSelectedTextKeyGesture();
        }

        else if (keyGesture.IsEqual(configManager.MousePassThroughModeKeyGesture))
        {
            MainWindow.Instance.HandlePassThroughKeyGesture();
        }

        else if (keyGesture.IsEqual(configManager.ScrollUpKeyGesture))
        {
            if (_popupListViewScrollViewer is not null)
            {
                int wheelScrollLines = SystemParameters.WheelScrollLines;
                for (int i = 0; i < wheelScrollLines; i++)
                {
                    _popupListViewScrollViewer.LineUp();
                }
            }
        }

        else if (keyGesture.IsEqual(configManager.ScrollDownKeyGesture))
        {
            if (_popupListViewScrollViewer is not null)
            {
                int wheelScrollLines = SystemParameters.WheelScrollLines;
                for (int i = 0; i < wheelScrollLines; i++)
                {
                    _popupListViewScrollViewer.LineDown();
                }
            }
        }

        else if (keyGesture.IsEqual(configManager.OpenLastCreatedNoteInAnkiKeyGesture))
        {
            return WindowsUtils.OpenLastestNoteInAnki();
        }

        else if (keyGesture.IsEqual(KeyGestureUtils.CtrlCKeyGesture))
        {
            return HandleCtrlCKeyGesture();
        }

        else if (keyGesture.IsEqual(KeyGestureUtils.AltF4KeyGesture))
        {
            HandleAltF4KeyGesture();
        }

        return Task.CompletedTask;
    }

    private void HandleMiningModeKeyGesture()
    {
        if (MiningMode)
        {
            return;
        }

        EnableMiningMode();
        DisplayResults();
        UpdatePosition(true, WindowsUtils.LastWebSocketTextWasVertical);

        ConfigManager configManager = ConfigManager.Instance;
        if (configManager.Focusable)
        {
            if (configManager.RestoreFocusToPreviouslyActiveWindow && PopupIndex is 0)
            {
                nint previousWindowHandle = WinApi.GetActiveWindowHandle();
                if (previousWindowHandle != MainWindow.Instance.WindowHandle && previousWindowHandle != WindowHandle)
                {
                    WindowsUtils.LastActiveWindowHandle = previousWindowHandle;
                }
            }

            if (!Activate())
            {
                WinApi.StealFocus(WindowHandle);
            }
        }

        _ = Focus();

        WinApi.BringToFront(WindowHandle);

        if (configManager.AutoHidePopupIfMouseIsNotOverIt)
        {
            MainWindow.Instance.SetPopupAutoHideTimer();
        }
    }

    private void HandleClosePopupKeyGesture()
    {
        if (PopupIndex is 0)
        {
            if (ConfigManager.Instance.AutoPauseOrResumeMpvOnHoverChange)
            {
                MainWindow.Instance.MouseEnterDueToFirstPopupHide = MainWindow.Instance.IsMouseWithinWindowBounds();
            }

            HidePopup();
            MainWindow.Instance.ChangeVisibility();
        }
        else
        {
            HidePopup();
        }
    }

    private void HandleShowAddNameWindowKeyGesture()
    {
        if (DictUtils.SingleDictTypeDicts[DictType.CustomNameDictionary].Ready && DictUtils.SingleDictTypeDicts[DictType.ProfileCustomNameDictionary].Ready)
        {
            MainWindow mainWindow = MainWindow.Instance;
            if (!MiningMode)
            {
                if (PopupIndex > 0)
                {
                    PopupWindow? popupWindow = PopupWindowUtils.PopupWindows[PopupIndex - 1];
                    Debug.Assert(popupWindow is not null);
                    popupWindow.ShowAddNameWindow(true);
                }

                else
                {
                    mainWindow.ShowAddNameWindow();
                }

                if (PopupIndex is 0)
                {
                    if (ConfigManager.Instance.AutoPauseOrResumeMpvOnHoverChange)
                    {
                        mainWindow.MouseEnterDueToFirstPopupHide = MainWindow.Instance.IsMouseWithinWindowBounds();
                    }

                    HidePopup();
                    mainWindow.ChangeVisibility();
                }
                else
                {
                    HidePopup();
                }
            }

            else
            {
                ShowAddNameWindow(false);
            }

            mainWindow.PopupAutoHideTimer.Start();
        }
    }

    private void HandleShowAddWordWindowKeyGesture()
    {
        if (DictUtils.SingleDictTypeDicts[DictType.CustomWordDictionary].Ready && DictUtils.SingleDictTypeDicts[DictType.ProfileCustomWordDictionary].Ready)
        {
            MainWindow mainWindow = MainWindow.Instance;
            if (!MiningMode)
            {
                if (PopupIndex > 0)
                {
                    PopupWindow? popupWindow = PopupWindowUtils.PopupWindows[PopupIndex - 1];
                    Debug.Assert(popupWindow is not null);
                    popupWindow.ShowAddWordWindow(true);
                }

                else
                {
                    mainWindow.ShowAddWordWindow();
                }

                if (PopupIndex is 0)
                {
                    if (ConfigManager.Instance.AutoPauseOrResumeMpvOnHoverChange)
                    {
                        mainWindow.MouseEnterDueToFirstPopupHide = MainWindow.Instance.IsMouseWithinWindowBounds();
                    }

                    HidePopup();
                    mainWindow.ChangeVisibility();
                }
                else
                {
                    HidePopup();
                }
            }

            else
            {
                ShowAddWordWindow(false);
            }

            mainWindow.PopupAutoHideTimer.Start();
        }
    }

    private void HandleSearchWithBrowserKeyGesture()
    {
        if (!MiningMode)
        {
            if (PopupIndex > 0)
            {
                PopupWindow? popupWindow = PopupWindowUtils.PopupWindows[PopupIndex - 1];
                Debug.Assert(popupWindow is not null);
                popupWindow.SearchWithBrowser(true);
            }
            else
            {
                MainWindow.Instance.SearchWithBrowser();
            }

            if (PopupIndex is 0)
            {
                if (ConfigManager.Instance.AutoPauseOrResumeMpvOnHoverChange)
                {
                    MainWindow.Instance.MouseEnterDueToFirstPopupHide = MainWindow.Instance.IsMouseWithinWindowBounds();
                }

                HidePopup();
                MainWindow.Instance.ChangeVisibility();
            }
            else
            {
                HidePopup();
            }
        }

        else
        {
            SearchWithBrowser(false);
        }
    }

    private async Task HandleSearchWithAnkiConnectKeyGesture()
    {
        if (!MiningMode)
        {
            if (PopupIndex > 0)
            {
                PopupWindow? popupWindow = PopupWindowUtils.PopupWindows[PopupIndex - 1];
                Debug.Assert(popupWindow is not null);
                await popupWindow.SearchWithAnkiConnect(true).ConfigureAwait(true);
            }
            else
            {
                await MainWindow.Instance.SearchWithAnkiConnect().ConfigureAwait(true);
            }

            if (PopupIndex is 0)
            {
                if (ConfigManager.Instance.AutoPauseOrResumeMpvOnHoverChange)
                {
                    MainWindow.Instance.MouseEnterDueToFirstPopupHide = MainWindow.Instance.IsMouseWithinWindowBounds();
                }

                HidePopup();
                MainWindow.Instance.ChangeVisibility();
            }
            else
            {
                HidePopup();
            }
        }

        else
        {
            await SearchWithAnkiConnect(false).ConfigureAwait(false);
        }
    }

    private void HandleNextDictKeyGesture()
    {
        bool foundSelectedButton = false;

        Button? nextButton = null;
        ItemCollection dictButtons = DictTabButtonsItemsControl.Items;
        int buttonCount = dictButtons.Count;
        for (int i = 0; i < buttonCount; i++)
        {
            Button? button = (Button?)dictButtons[i];
            Debug.Assert(button is not null);

            if (button.Background == Brushes.DodgerBlue)
            {
                foundSelectedButton = true;
                continue;
            }

            if (foundSelectedButton && button.IsEnabled)
            {
                nextButton = button;
                break;
            }
        }

        ClickDictTypeButton(nextButton ?? AllDictionaryTabButton);
    }

    private void HandlePreviousDictKeyGesture()
    {
        bool foundSelectedButton = false;
        Button? previousButton = null;

        ItemCollection dictButtons = DictTabButtonsItemsControl.Items;
        int dictCount = dictButtons.Count;
        for (int i = dictCount - 1; i >= 0; i--)
        {
            Button? button = (Button?)dictButtons[i];
            Debug.Assert(button is not null);

            if (button.Background == Brushes.DodgerBlue)
            {
                foundSelectedButton = true;
                continue;
            }

            if (foundSelectedButton && button.IsEnabled)
            {
                previousButton = button;
                break;
            }
        }

        if (previousButton is not null)
        {
            ClickDictTypeButton(previousButton);
        }
        else
        {
            for (int i = dictCount - 1; i > 0; i--)
            {
                Button? button = (Button?)dictButtons[i];
                Debug.Assert(button is not null);

                if (button.IsEnabled)
                {
                    ClickDictTypeButton(button);
                    break;
                }
            }
        }
    }

    private Task HandleLookupCategoryKeyGesture(LookupCategory lookupCategory)
    {
        ConfigManager configManager = ConfigManager.Instance;
        CoreConfigManager coreConfigManager = CoreConfigManager.Instance;
        coreConfigManager.LookupCategory = coreConfigManager.LookupCategory == lookupCategory
            ? LookupCategory.All
            : lookupCategory;

        if (Opacity is not 0 && PreviousTextBox is not null)
        {
            if (PopupIndex is 0)
            {
                if (configManager.AutoPauseOrResumeMpvOnHoverChange)
                {
                    MainWindow.Instance.MouseEnterDueToFirstPopupHide = MainWindow.Instance.IsMouseWithinWindowBounds();
                }
            }

            HidePopup();

            return configManager.LookupOnSelectOnly
                ? LookupOnSelect(PreviousTextBox)
                : LookupOnMouseMoveOrClick(PreviousTextBox, configManager.LookupOnMouseClickOnly);
        }

        return Task.CompletedTask;
    }

    private void EnableMiningMode()
    {
        MiningMode = true;
        if (PopupIndex is 0)
        {
            WinApi.SubscribeToWindowReorder();
        }

        if (PopupWindowUtils.TransparentDueToAutoLookup)
        {
            WinApi.UnsetTransparentStyle(WindowHandle);
            PopupWindowUtils.TransparentDueToAutoLookup = false;
        }

        TitleBarGrid.Visibility = Visibility.Visible;
        if (ConfigManager.Instance.ShowDictionaryTabsInMiningMode)
        {
            DictTabButtonsItemsControl.Visibility = Visibility.Visible;
        }
    }

    private static void HandleToggleMinimizedStateKeyGesture()
    {
        PopupWindowUtils.HidePopups(0);

        ConfigManager configManager = ConfigManager.Instance;
        if (configManager.Focusable)
        {
            MainWindow.Instance.WindowState = MainWindow.Instance.WindowState is WindowState.Minimized
                ? WindowState.Normal
                : WindowState.Minimized;
        }

        else
        {
            if (MainWindow.Instance.WindowState is WindowState.Minimized)
            {
                WinApi.RestoreWindow(MainWindow.Instance.WindowHandle);
            }

            else
            {
                WinApi.MinimizeWindow(MainWindow.Instance.WindowHandle);

                if (configManager.AutoPauseOrResumeMpvOnHoverChange)
                {
                    MpvUtils.ResumePlayback().SafeFireAndForget("Unexpected error while resuming playback");
                }
            }
        }
    }

    private Task HandleSelectedTextToSpeechKeyGesture()
    {
        if (MiningMode && SpeechSynthesisUtils.InstalledVoiceWithHighestPriority is not null)
        {
            string text;
            if (PopupListView.SelectedItem is not null)
            {
                int listViewItemIndex = ((LookupDisplayResult)PopupListView.SelectedItem).Index;
                text = LastLookupResults[listViewItemIndex].PrimarySpelling;
            }
            else
            {
                TextBox? lastInteractedTextBox = _lastInteractedTextBox;
                text = lastInteractedTextBox is not null && lastInteractedTextBox.SelectionLength > 0
                    ? lastInteractedTextBox.SelectedText
                    : LastLookupResults[_listViewItemIndex].PrimarySpelling;
            }

            return SpeechSynthesisUtils.TextToSpeech(SpeechSynthesisUtils.InstalledVoiceWithHighestPriority, text, AudioUtils.StartAudioRequest());
        }

        return Task.CompletedTask;
    }

    private Task HandleLookupSelectedTextKeyGesture()
    {
        if (MiningMode)
        {
            TextBox? lastInteractedTextBox = _lastInteractedTextBox;
            if (lastInteractedTextBox is not null && lastInteractedTextBox.SelectionLength > 0 && PopupIndex < PopupWindowUtils.MaxPopupWindowsIndex)
            {
                PopupWindow? childPopupWindow = PopupWindowUtils.PopupWindows[PopupIndex + 1];
                if (childPopupWindow is null)
                {
                    childPopupWindow = new PopupWindow(PopupIndex + 1)
                    {
                        Owner = this
                    };

                    childPopupWindow.Show();

                    PopupWindowUtils.PopupWindows[PopupIndex + 1] = childPopupWindow;
                }

                return childPopupWindow.LookupOnSelect(lastInteractedTextBox);
            }
        }

        else if (PopupIndex > 0)
        {
            PopupWindow? popupWindow = PopupWindowUtils.PopupWindows[PopupIndex - 1];
            Debug.Assert(popupWindow is not null);

            TextBox? lastInteractedTextBox = popupWindow._lastInteractedTextBox;
            if (lastInteractedTextBox is not null && lastInteractedTextBox.SelectionLength > 0)
            {
                return LookupOnSelect(lastInteractedTextBox);
            }
        }

        else
        {
            return MainWindow.Instance.FirstPopupWindow.LookupOnSelect(MainWindow.Instance.MainTextBox);
        }

        return Task.CompletedTask;
    }

    private Task HandleCtrlCKeyGesture()
    {
        string? textToCopy = _lastInteractedTextBox?.SelectedText;
        if (string.IsNullOrEmpty(textToCopy))
        {
            textToCopy = PreviousTextBox?.SelectedText;
        }

        return !string.IsNullOrEmpty(textToCopy)
            ? WindowsUtils.CopyTextToClipboard(textToCopy)
            : Task.CompletedTask;
    }

    private void HandleAltF4KeyGesture()
    {
        if (PopupIndex is 0)
        {
            if (ConfigManager.Instance.AutoPauseOrResumeMpvOnHoverChange)
            {
                MainWindow.Instance.MouseEnterDueToFirstPopupHide = MainWindow.Instance.IsMouseWithinWindowBounds();
            }

            HidePopup();
            MainWindow.Instance.ChangeVisibility();
        }
        else
        {
            HidePopup();
        }
    }

    private Task PlayAudio(bool useSelectedListViewItemIfItExists)
    {
        if (LastLookupResults.Length is 0)
        {
            return Task.CompletedTask;
        }

        int listViewItemIndex = PopupListView.SelectedItem is not null && useSelectedListViewItemIfItExists
            ? ((LookupDisplayResult)PopupListView.SelectedItem).Index
            : _listViewItemIndex;

        LookupResult lastLookupResult = LastLookupResults[listViewItemIndex];
        string primarySpelling = lastLookupResult.PrimarySpelling;
        string? reading = lastLookupResult.Readings?[0];

        return PopupWindowUtils.PlayAudio(primarySpelling, reading);
    }

    private void OnMouseEnter(object sender, MouseEventArgs e)
    {
        ConfigManager configManager = ConfigManager.Instance;
        PopupWindow? childPopupWindow = PopupWindowUtils.PopupWindows[PopupIndex + 1];
        if (configManager is { LookupOnSelectOnly: false, LookupOnMouseClickOnly: false }
            && childPopupWindow is { Opacity: not 0, MiningMode: false })
        {
            childPopupWindow.HidePopup();
        }

        MainWindow mainWindow = MainWindow.Instance;
        if (MiningMode)
        {
            if (childPopupWindow is null || childPopupWindow.Opacity is 0)
            {
                mainWindow.PopupAutoHideTimer.Stop();
            }

            return;
        }

        if (UnavoidableMouseEnter
            || (configManager.FixedPopupPositioning && PopupIndex is 0))
        {
            return;
        }

        if (PopupIndex is 0)
        {
            if (configManager.AutoPauseOrResumeMpvOnHoverChange)
            {
                mainWindow.MouseEnterDueToFirstPopupHide = MainWindow.Instance.IsMouseWithinWindowBounds();
            }

            HidePopup();
            mainWindow.ChangeVisibility();
        }
        else
        {
            HidePopup();
        }
    }

    // ReSharper disable once AsyncVoidMethod
    private async void TextBox_PreviewMouseUp(object sender, MouseButtonEventArgs e)
    {
        TextBox textBox = (TextBox)sender;
        _lastInteractedTextBox = textBox;
        LastSelectedText = _lastInteractedTextBox.SelectedText;

        ConfigManager configManager = ConfigManager.Instance;
        if (configManager.InactiveLookupMode
            || (configManager.RequireLookupKeyPress && !configManager.LookupKeyKeyGesture.IsPressed())
            || ((!configManager.LookupOnSelectOnly || e.ChangedButton is not MouseButton.Left)
                && (!configManager.LookupOnMouseClickOnly || e.ChangedButton != configManager.LookupOnClickMouseButton)))
        {
            return;
        }

        await HandleTextBoxMouseUp(textBox).ConfigureAwait(false);
    }

    // ReSharper disable once AsyncVoidMethod
    private async void PrimarySpellingTextBox_PreviewMouseUp(object sender, MouseButtonEventArgs e)
    {
        TextBox textBox = (TextBox)sender;
        _lastInteractedTextBox = textBox;
        LastSelectedText = _lastInteractedTextBox.SelectedText;

        ConfigManager configManager = ConfigManager.Instance;
        if (configManager.InactiveLookupMode
            || (configManager.RequireLookupKeyPress && !configManager.LookupKeyKeyGesture.IsPressed())
            || ((!configManager.LookupOnSelectOnly || e.ChangedButton is not MouseButton.Left)
                && (!configManager.LookupOnMouseClickOnly || e.ChangedButton != configManager.LookupOnClickMouseButton)))
        {
            if ((configManager.LookupOnMouseClickOnly
                || configManager.LookupOnSelectOnly
                || e.ChangedButton != configManager.MiningModeMouseButton)
                    && e.ChangedButton == configManager.MinePrimarySpellingMouseButton)
            {
                await HandleMining(true, false).ConfigureAwait(false);
            }
        }
        else
        {
            await HandleTextBoxMouseUp(textBox).ConfigureAwait(false);
        }
    }

    private Task HandleTextBoxMouseUp(TextBox textBox)
    {
        if (PopupIndex >= PopupWindowUtils.MaxPopupWindowsIndex)
        {
            return Task.CompletedTask;
        }

        PopupWindow? childPopupWindow = PopupWindowUtils.PopupWindows[PopupIndex + 1];
        if (childPopupWindow is null)
        {
            childPopupWindow = new PopupWindow(PopupIndex + 1)
            {
                Owner = this
            };

            childPopupWindow.Show();

            PopupWindowUtils.PopupWindows[PopupIndex + 1] = childPopupWindow;
        }

        return ConfigManager.Instance.LookupOnSelectOnly
            ? childPopupWindow.LookupOnSelect(textBox)
            : childPopupWindow.LookupOnMouseMoveOrClick(textBox, true);
    }

    private void OnMouseLeave(object sender, MouseEventArgs e)
    {
        PopupWindow? childPopupWindow = PopupWindowUtils.PopupWindows[PopupIndex + 1];
        if (childPopupWindow is { Opacity: not 0, MiningMode: false, UnavoidableMouseEnter: false })
        {
            childPopupWindow.HidePopup();
        }

        if (IsMouseOver)
        {
            return;
        }

        if (MiningMode)
        {
            if (ConfigManager.Instance.AutoHidePopupIfMouseIsNotOverIt)
            {
                if (PopupContextMenu.IsVisible
                    || DefinitionsTextBoxContextMenu.IsVisible
                    || TitleBarContextMenu.IsVisible
                    || DictTabButtonsItemsControlContextMenu.IsVisible
                    || ReadingSelectionWindow.IsItVisible()
                    || MiningSelectionWindow.IsItVisible()
                    || AddWordWindow.IsItVisible()
                    || AddNameWindow.IsItVisible())
                {
                    MainWindow.Instance.PopupAutoHideTimer.Stop();
                }

                else if (childPopupWindow is null || childPopupWindow.Opacity is 0)
                {
                    MainWindow mainWindow = MainWindow.Instance;
                    mainWindow.PopupAutoHideTimer.Stop();
                    mainWindow.PopupAutoHideTimer.Start();
                }
            }
        }

        else
        {
            if (PopupIndex is 0)
            {
                TextBox mainTextBox = MainWindow.Instance.MainTextBox;
                bool isMouseOverMainTextBox = MainWindow.Instance.IsMouseOver;
                if (isMouseOverMainTextBox)
                {
                    int charPosition = mainTextBox.GetCharacterIndexFromPoint(Mouse.GetPosition(mainTextBox), false);
                    if (charPosition >= 0)
                    {
                        return;
                    }
                }

                if (ConfigManager.Instance.AutoPauseOrResumeMpvOnHoverChange)
                {
                    MainWindow.Instance.MouseEnterDueToFirstPopupHide = MainWindow.Instance.IsMouseWithinWindowBounds();
                }

                HidePopup();
                MainWindow.Instance.ChangeVisibility();
            }
            else
            {
                HidePopup();
            }
        }
    }

    private void UpdateDictTypeButtons()
    {
        if (!DictUtils.DictsReady || NeedToUpdateDictTypeButtons.TrySetFalse())
        {
            RebuildDictButtons();
        }

        bool needToResetBackgroundColor = AllDictionaryTabButton.Background != Brushes.DodgerBlue;
        if (needToResetBackgroundColor)
        {
            AllDictionaryTabButton.Background = Brushes.DodgerBlue;
        }

        ConfigManager configManager = ConfigManager.Instance;
        bool hideWithNoResults = configManager.HideDictTabsWithNoResults;
        for (int i = 1; i < _dictTypeButtons.Count; i++)
        {
            Button button = _dictTypeButtons[i];
            if (needToResetBackgroundColor && button.Background == Brushes.DodgerBlue)
            {
                button.ClearValue(BackgroundProperty);
                needToResetBackgroundColor = false;
            }

            bool hasResults = _dictsWithResults.Contains((Dict)button.Tag);
            button.IsEnabled = hasResults;
            if (hideWithNoResults)
            {
                button.Visibility = hasResults
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            }
        }
    }

    private void RebuildDictButtons()
    {
        for (int i = 1; i < _dictTypeButtons.Count; i++)
        {
            Button oldButton = _dictTypeButtons[i];
            oldButton.Click -= DictTypeButtonOnClick;
        }

        List<Button> buttons = new(DictUtils.Dicts.Values.Count);
        IOrderedEnumerable<Dict> orderedDicts = DictUtils.Dicts.Values.OrderBy(static dict => dict.Priority);
        foreach (Dict dict in orderedDicts)
        {
            if (dict.Type is not DictType.PitchAccentYomichan)
            {
                Button button = new()
                {
                    Content = dict.Name,
                    Tag = dict,
                    Cursor = Cursors.Arrow
                };

                button.SetValue(VerticalAlignmentProperty, PopupWindowUtils.BoxedVerticalAlignmentTop);
                button.SetValue(VerticalContentAlignmentProperty, PopupWindowUtils.BoxedVerticalAlignmentCenter);
                button.SetValue(MarginProperty, PopupWindowUtils.BoxedThickness2000);
                button.SetValue(HorizontalAlignmentProperty, PopupWindowUtils.BoxedHorizontalAlignmentLeft);
                button.SetValue(HorizontalContentAlignmentProperty, PopupWindowUtils.BoxedHorizontalAlignmentCenter);
                button.SetValue(PaddingProperty, PopupWindowUtils.BoxedThickness5353);
                button.SetValue(HeightProperty, PopupWindowUtils.BoxedDoubleNotANumber);
                button.SetValue(WidthProperty, PopupWindowUtils.BoxedDoubleNotANumber);
                button.SetValue(FontSizeProperty, PopupContentGenerator.BoxedPopupDictionaryTabFontSize);

                button.Click += DictTypeButtonOnClick;
                buttons.Add(button);
            }
        }

        UpdateDictTypeButtonsItemsSource(buttons.AsReadOnlySpan());
    }

    private void UpdateDictTypeButtonsItemsSource(ReadOnlySpan<Button> buttons)
    {
        int currentDictButtonCount = _dictTypeButtons.Count - 1;
        int newDictButtonCount = buttons.Length;
        int sharedDictButtonCount = Math.Min(currentDictButtonCount, newDictButtonCount);

        for (int i = 0; i < sharedDictButtonCount; i++)
        {
            _dictTypeButtons[i + 1] = buttons[i];
        }

        if (newDictButtonCount > currentDictButtonCount)
        {
            for (int i = currentDictButtonCount; i < newDictButtonCount; i++)
            {
                _dictTypeButtons.Add(buttons[i]);
            }
        }
        else if (newDictButtonCount < currentDictButtonCount)
        {
            for (int i = _dictTypeButtons.Count - 1; i > newDictButtonCount; i--)
            {
                _dictTypeButtons.RemoveAt(i);
            }
        }
    }

    public void MakeDictTypeButtonsVisible()
    {
        for (int i = 1; i < _dictTypeButtons.Count; i++)
        {
            Button button = _dictTypeButtons[i];
            button.Visibility = Visibility.Visible;
        }
    }

    private void DictTypeButtonOnClick(object sender, RoutedEventArgs e)
    {
        ClickDictTypeButton((Button)sender);
    }

    private void ClickDictTypeButton(Button button)
    {
        foreach (Button dictTypeButton in _dictTypeButtons)
        {
            dictTypeButton.ClearValue(BackgroundProperty);
        }

        button.Background = Brushes.DodgerBlue;

        bool isAllButton = button == AllDictionaryTabButton;
        if (isAllButton)
        {
            PopupListView.Items.Filter = PopupWindowUtils.NoAllDictFilter;
        }

        else
        {
            _filteredDict = (Dict)button.Tag;
            PopupListView.Items.Filter = DictFilter;
        }

        if (PopupListView.Items.Count > 0)
        {
            object? firstItem = PopupListView.Items[0];
            Debug.Assert(firstItem is LookupDisplayResult);
            PopupListView.ScrollIntoView(firstItem);
        }

        UpdateLayout();

        Debug.Assert(_popupListViewScrollViewer is not null);
        _popupListViewScrollViewer.ScrollToTop();
        _firstVisibleListViewItemIndex = GetFirstVisibleListViewItemIndex();
        _listViewItemIndex = _firstVisibleListViewItemIndex;
        LastSelectedText = LastLookupResults[_listViewItemIndex].PrimarySpelling;

        WindowsUtils.Unselect(_lastInteractedTextBox);
        _lastInteractedTextBox = null;
    }

    private bool DictFilter(object item)
    {
        LookupDisplayResult items = (LookupDisplayResult)item;
        return items.LookupResult.Dict == _filteredDict;
    }

    private void ContextMenu_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        bool contextMenuBecameInvisible = !(bool)e.NewValue;
        if (contextMenuBecameInvisible)
        {
            if (LastLookupResults.Length > _listViewItemIndexAfterContextMenuIsClosed)
            {
                _listViewItemIndex = _listViewItemIndexAfterContextMenuIsClosed;
                LastSelectedText = LastLookupResults[_listViewItemIndexAfterContextMenuIsClosed].PrimarySpelling;

                if (!IsMouseOver
                    && !PopupContextMenu.IsVisible
                    && !DefinitionsTextBoxContextMenu.IsVisible
                    && !TitleBarContextMenu.IsVisible
                    && !DictTabButtonsItemsControlContextMenu.IsVisible
                    && !AddWordWindow.IsItVisible()
                    && !AddNameWindow.IsItVisible())
                {
                    MainWindow.Instance.PopupAutoHideTimer.Start();
                }
            }
        }
    }

    private void Window_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        _lookupDelayTimer.IsEnabled = false;
        _enableMiningModeTimer.IsEnabled = false;
        ReadingSelectionWindow.HideWindow();
        MiningSelectionWindow.CloseWindow();

        ConfigManager configManager = ConfigManager.Instance;
        PopupWindow? childPopupWindow = PopupWindowUtils.PopupWindows[PopupIndex + 1];
        if (childPopupWindow is not null
            && e.ChangedButton is not MouseButton.Right
            && e.ChangedButton != configManager.MiningModeMouseButton)
        {
            PopupWindowUtils.HidePopups(childPopupWindow.PopupIndex);
        }
        else if (e.ChangedButton == configManager.MiningModeMouseButton)
        {
            if (!MiningMode)
            {
                ShowMiningModeResults();
            }

            else if (childPopupWindow is not null && childPopupWindow.Opacity is not 0)
            {
                if (!childPopupWindow.MiningMode)
                {
                    childPopupWindow.ShowMiningModeResults();
                }
                else
                {
                    PopupWindowUtils.HidePopups(childPopupWindow.PopupIndex);
                }
            }
        }
    }

    private void ToggleVisibilityOfDictTabs(object sender, RoutedEventArgs e)
    {
        ToggleVisibilityOfDictTabs();
    }

    private void ToggleVisibilityOfDictTabs()
    {
        if (!MiningMode)
        {
            return;
        }

        DictTabButtonsItemsControl.Visibility = DictTabButtonsItemsControl.Visibility is Visibility.Visible
            ? Visibility.Collapsed
            : Visibility.Visible;
    }

    private void HidePopup(object sender, RoutedEventArgs e)
    {
        if (PopupIndex is 0)
        {
            if (ConfigManager.Instance.AutoPauseOrResumeMpvOnHoverChange)
            {
                MainWindow.Instance.MouseEnterDueToFirstPopupHide = MainWindow.Instance.IsMouseWithinWindowBounds();
            }

            HidePopup();
            MainWindow.Instance.ChangeVisibility();
        }
        else
        {
            HidePopup();
        }
    }

    public void HidePopup()
    {
        if (Opacity is 0)
        {
            return;
        }

        ReadingSelectionWindow.HideWindow();
        MiningSelectionWindow.CloseWindow();

        _lookupDelayTimer.IsEnabled = false;
        _enableMiningModeTimer.IsEnabled = false;

        PopupWindow? childPopupWindow = PopupWindowUtils.PopupWindows[PopupIndex + 1];
        bool isFirstPopup = PopupIndex is 0;
        if (isFirstPopup && childPopupWindow is not null)
        {
            childPopupWindow.Close();
            PopupWindowUtils.PopupWindows[PopupIndex + 1] = null;
        }

        MiningMode = false;
        if (isFirstPopup)
        {
            WinApi.UnsubscribeFromWindowReorder();
        }

        TitleBarGrid.Visibility = Visibility.Collapsed;
        DictTabButtonsItemsControl.Visibility = Visibility.Collapsed;

        Debug.Assert(_popupListViewScrollViewer is not null);
        _popupListViewScrollViewer.ScrollToTop();
        PopupListView.UpdateLayout();

        PopupListView.ItemsSource = null;
        _lastLookedUpText = "";
        _currentSourceText = "";
        _listViewItemIndex = 0;
        _firstVisibleListViewItemIndex = 0;
        CurrentSourceTextCharPosition = 0;
        _lastInteractedTextBox = null;

        _enableMiningModeTimer.Stop();
        _lookupDelayTimer.Stop();
        _lastCharPosition = -1;

        if (_duplicateCheckCancellationTokenSource is not null)
        {
            CancellationTokenSource duplicateCheckCancellationTokenSource = _duplicateCheckCancellationTokenSource;
            _duplicateCheckCancellationTokenSource = null;
            duplicateCheckCancellationTokenSource.Cancel();
            duplicateCheckCancellationTokenSource.Dispose();
        }

        MainWindow.Instance.PopupAutoHideTimer.Stop();

        Opacity = 0d;
        UpdateLayout();

        if (AddNameWindow.IsItVisible() || AddWordWindow.IsItVisible())
        {
            return;
        }

        ConfigManager configManager = ConfigManager.Instance;
        if (isFirstPopup)
        {
            WinApi.ActivateWindow(MainWindow.Instance.WindowHandle);

            if (configManager.HighlightLongestMatch && !MainWindow.Instance.ContextMenuIsOpening)
            {
                WindowsUtils.Unselect(PreviousTextBox);
            }
        }

        else
        {
            PopupWindow? previousPopup = PopupWindowUtils.PopupWindows[PopupIndex - 1];
            Debug.Assert(previousPopup is not null);

            if (previousPopup.Opacity is not 0)
            {
                WinApi.ActivateWindow(previousPopup.WindowHandle);
            }

            if (configManager.HighlightLongestMatch && !previousPopup._contextMenuIsOpening)
            {
                WindowsUtils.Unselect(PreviousTextBox);
            }
        }
    }

    private void Window_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        HandleContextMenuOpening();
    }

    private void HandleContextMenuOpening()
    {
        _lookupDelayTimer.IsEnabled = false;
        _enableMiningModeTimer.IsEnabled = false;
        _contextMenuIsOpening = true;
        PopupWindowUtils.HidePopups(PopupIndex + 1);
        _contextMenuIsOpening = false;
    }

    private void PopupListView_MouseLeave(object sender, MouseEventArgs e)
    {
        if (!PopupContextMenu.IsVisible
            && !DefinitionsTextBoxContextMenu.IsVisible
            && !TitleBarContextMenu.IsVisible
            && !DictTabButtonsItemsControlContextMenu.IsVisible
            && LastLookupResults.Length > 0)
        {
            _listViewItemIndex = _firstVisibleListViewItemIndex;
            LastSelectedText = LastLookupResults[_listViewItemIndex].PrimarySpelling;
        }
    }

    private ListViewItem? GetListViewItem(int resultIndex)
    {
        ItemContainerGenerator generator = PopupListView.ItemContainerGenerator;
        ReadOnlyCollection<object> items = generator.Items;
        for (int i = 0; i < items.Count; i++)
        {
            LookupDisplayResult lookupDisplayResult = (LookupDisplayResult)items[i];
            if (lookupDisplayResult.Index == resultIndex)
            {
                return (ListViewItem?)generator.ContainerFromIndex(i);
            }
        }

        return null;
    }

    public TextBox? GetDefinitionTextBox(int listViewIndex)
    {
        ItemContainerGenerator generator = PopupListView.ItemContainerGenerator;
        ReadOnlyCollection<object> items = generator.Items;
        for (int i = 0; i < items.Count; i++)
        {
            LookupDisplayResult lookupDisplayResult = (LookupDisplayResult)items[i];
            if (lookupDisplayResult.Index == listViewIndex)
            {
                ListViewItem container = (ListViewItem)generator.ContainerFromIndex(i);
                return container.GetChildByName<TextBox>(nameof(LookupResult.FormattedDefinitions));
            }
        }

        return null;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        if (PopupIndex is 0)
        {
            if (ConfigManager.Instance.AutoPauseOrResumeMpvOnHoverChange)
            {
                MainWindow.Instance.MouseEnterDueToFirstPopupHide = MainWindow.Instance.IsMouseWithinWindowBounds();
            }

            HidePopup();
            MainWindow.Instance.ChangeVisibility();
        }
        else
        {
            HidePopup();
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton is MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    public void SetSizeToContent(bool dynamicWidth, bool dynamicHeight, double maxWidth, double maxHeight, double minWidth, double minHeight)
    {
        MaxHeight = maxHeight;
        MaxWidth = maxWidth;
        MinHeight = minHeight;
        MinWidth = minWidth;

        if (dynamicWidth && dynamicHeight)
        {
            SizeToContent = SizeToContent.WidthAndHeight;
        }

        else if (dynamicHeight)
        {
            SizeToContent = SizeToContent.Height;
            Width = maxWidth;
        }

        else if (dynamicWidth)
        {
            SizeToContent = SizeToContent.Width;
            Height = maxHeight;
        }

        else
        {
            SizeToContent = SizeToContent.Manual;
            Height = maxHeight;
            Width = maxWidth;
        }
    }

    public void ShowMiningModeResults()
    {
        EnableMiningMode();
        DisplayResults();
        UpdatePosition(false, false);

        ConfigManager configManager = ConfigManager.Instance;

        if (configManager.Focusable)
        {
            if (configManager.RestoreFocusToPreviouslyActiveWindow && PopupIndex is 0)
            {
                nint previousWindowHandle = WinApi.GetActiveWindowHandle();
                if (previousWindowHandle != MainWindow.Instance.WindowHandle && previousWindowHandle != WindowHandle)
                {
                    WindowsUtils.LastActiveWindowHandle = previousWindowHandle;
                }
            }

            if (!Activate())
            {
                WinApi.StealFocus(WindowHandle);
            }
        }

        _ = Focus();

        WinApi.BringToFront(WindowHandle);

        if (configManager.AutoHidePopupIfMouseIsNotOverIt)
        {
            MainWindow.Instance.SetPopupAutoHideTimer();
        }
    }

    private void PopupListView_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        PopupWindow? childPopupWindow = PopupWindowUtils.PopupWindows[PopupIndex + 1];
        if ((childPopupWindow is not null && childPopupWindow.Opacity is not 0)
            || ReadingSelectionWindow.IsItVisible()
            || MiningSelectionWindow.IsItVisible())
        {
            e.Handled = true;
        }
    }

    private void Window_Closed(object sender, EventArgs e)
    {
        Dispose();
    }

    public void Dispose()
    {
        WinApi.UnsubscribeFromWndProc(this);
        Owner = null;
        PopupWindowUtils.PopupWindows[PopupIndex] = null;
        PreviousTextBox = null;
        _lastInteractedTextBox = null;
        LastSelectedText = null;
        _lastLookedUpText = null;
        _filteredDict = null;
        _popupListViewScrollViewer = null;
        DictTabButtonsItemsControl.ItemsSource = null;
        PopupListView.ItemsSource = null;
        _dictTypeButtons.Clear();
        LastLookupResults = [];
        _dictsWithResults.Clear();
        AllDictionaryTabButton.Click -= DictTypeButtonOnClick;
        _lookupDelayTimer.Stop();
        _lookupDelayTimer.Tick -= LookupDelayTimer_Elapsed;
        _enableMiningModeTimer.Stop();
        _enableMiningModeTimer.Tick -= EnableMiningModeTimer_Elapsed;

        if (_duplicateCheckCancellationTokenSource is not null)
        {
            _duplicateCheckCancellationTokenSource.Cancel();
            _duplicateCheckCancellationTokenSource.Dispose();
            _duplicateCheckCancellationTokenSource = null;
        }
    }
}
