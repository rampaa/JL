using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using HandyControl.Tools;
using JL.Core.Audio;
using JL.Core.Config;
using JL.Core.Dicts;
using JL.Core.External;
using JL.Core.External.LLM;
using JL.Core.Freqs;
using JL.Core.Japanese;
using JL.Core.Lookup;
using JL.Core.Network.WebSocket;
using JL.Core.Statistics;
using JL.Core.Utilities;
using JL.Core.Utilities.Bool;
using JL.Core.Utilities.Database;
using JL.Windows.Backlog;
using JL.Windows.Config;
using JL.Windows.External.Magpie;
using JL.Windows.External.Tsukikage;
using JL.Windows.GUI.Audio;
using JL.Windows.GUI.Dictionary;
using JL.Windows.GUI.Frequency;
using JL.Windows.GUI.Popup;
using JL.Windows.Interop;
using JL.Windows.SpeechSynthesis;
using JL.Windows.Utilities;
using Microsoft.Data.Sqlite;
using Microsoft.Win32;
using Point = System.Windows.Point;
using Rectangle = System.Drawing.Rectangle;
using Screen = System.Windows.Forms.Screen;

namespace JL.Windows.GUI;

/// <summary>
/// Interaction logic for MainWindow.xaml
/// </summary>
internal sealed partial class MainWindow : IDisposable
{
    public static readonly MainWindow Instance = new();

    private static long s_lastTextCopyTimestamp;
    private static DpiScale? s_previousDpi;

    private bool _contextMenuIsClosed = true;
    private (string Term, string Prompt)? _usageExplanation;
    private bool _passThroughMode; // = false;
    private Point _swipeStartPoint;
    private readonly InputMethod? _input = InputMethod.Current;
    private Point _lastMouseMovePosition;
    private readonly DispatcherTimer _lookupDelayTimer;
    private readonly DispatcherTimer _tsukikageLookupDelayTimer;
    public DispatcherTimer PopupAutoHideTimer { get; }

    private int _lastCharPosition = -1;

    private string? _webSocketTextToProcess;
    private bool _webSocketTextIsTsukikage; // = false;
    private bool _processingWebSocketText; // = false;
    private readonly Lock _webSocketTextLock = new();

    public nint WindowHandle { get; private set; }
    public PopupWindow FirstPopupWindow { get; }

    public bool ContextMenuIsOpening { get; private set; } // = false;
    public bool MouseEnterDueToFirstPopupHide { get; set; } // = false;

    public double LeftPositionBeforeResolutionChange { get; set; }
    public double TopPositionBeforeResolutionChange { get; set; }
    public double HeightBeforeResolutionChange { get; set; }
    public double WidthBeforeResolutionChange { get; set; }

    private static readonly AtomicBool s_closingEventStarted = new(false);
    private Task? _cleanupTask;

    private readonly BlurEffect _blurEffect = new()
    {
        Radius = 30d,
        KernelType = KernelType.Gaussian,
        RenderingBias = RenderingBias.Performance
    };

    private MainWindow()
    {
        InitializeComponent();
        ConfigHelper.Instance.SetLang("en");
        FirstPopupWindow = new PopupWindow(0);

        _lookupDelayTimer = new DispatcherTimer
        {
            IsEnabled = false
        };
        _lookupDelayTimer.Tick += LookupDelayTimer_Elapsed;

        _tsukikageLookupDelayTimer = new DispatcherTimer
        {
            IsEnabled = false
        };
        _tsukikageLookupDelayTimer.Tick += TsukikageLookupDelayTimer_Elapsed;

        PopupAutoHideTimer = new DispatcherTimer
        {
            IsEnabled = false
        };
        PopupAutoHideTimer.Tick += PopupAutoHideTimerEvent;
    }

    // ReSharper disable once AsyncVoidMethod
    protected override async void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        WindowHandle = new WindowInteropHelper(this).Handle;
        WinApi.SetCompositedAndNoRedirectionBitmapStyle(WindowHandle);
        WinApi.SubscribeToWndProc(this);

        SystemEvents.DisplaySettingsChanged += DisplaySettingsChanged;

        MagpieUtils.RegisterToMagpieScalingChangedMessage(WindowHandle);

        ConfigDBManager.CreateDB();

        SqliteConnection? readOnlyConnection = ConfigDBManager.CreateReadOnlyDBConnection();
        Debug.Assert(readOnlyConnection is not null);
        await using (readOnlyConnection.ConfigureAwait(true))
        {
            ProfileDBUtils.SetCurrentProfileFromDB(readOnlyConnection);
            StatsDBUtils.SetStatsFromDB(readOnlyConnection);
        }

        _blurEffect.Freeze();

        ConfigManager configManager = ConfigManager.Instance;
        // ReSharper disable once UseAwaitUsing
        using (SqliteConnection connection = ConfigDBManager.CreateReadWriteDBConnection())
        {
            configManager.ApplyPreferences(connection, ConfigDBManager.GetAllConfigs(connection));
        }

        RegexReplacerUtils.PopulateRegexReplacements();

        if (configManager.AlwaysOnTop)
        {
            WinApi.BringToFront(WindowHandle);
        }

        if (CoreConfigManager.Instance.CaptureTextFromClipboard)
        {
            _ = await CopyFromClipboard().ConfigureAwait(true);
        }

        FirstPopupWindow.Owner = this;

        // Can't use ActivateWindow for FirstPopupWindow if it's not shown at least once
        FirstPopupWindow.Show();
        FirstPopupWindow.HidePopup();

        FocusManager.SetFocusedElement(this, MainTextBox);
        // Makes caret/highlight visible without any mouse click
        EditingCommands.MoveLeftByCharacter.Execute(null, MainTextBox);

        MagpieUtils.Init();

        await WindowsUtils.InitializeMainWindow().ConfigureAwait(false);
    }

    private async Task<bool> CopyFromClipboard()
    {
        while (Clipboard.ContainsText())
        {
            try
            {
                string text = Clipboard.GetText();
                WindowsUtils.LastWebSocketTextWasVertical = false;
                return CopyText(text, false, true);
            }
            catch (ExternalException ex)
            {
                LoggerManager.Logger.Warning(ex, "CopyFromClipboard failed");
                await Task.Delay(5).ConfigureAwait(true);
            }
        }

        return false;
    }

    public async Task CopyFromWebSocket(string text, bool tsukikage)
    {
        lock (_webSocketTextLock)
        {
            _webSocketTextToProcess = text;
            _webSocketTextIsTsukikage = tsukikage;
            if (_processingWebSocketText)
            {
                return;
            }

            _processingWebSocketText = true;
        }

        while (true)
        {
            string? currentText;
            bool currentTsukikage;
            lock (_webSocketTextLock)
            {
                currentText = _webSocketTextToProcess;
                if (currentText is null)
                {
                    _processingWebSocketText = false;
                    return;
                }

                currentTsukikage = _webSocketTextIsTsukikage;
                _webSocketTextToProcess = null;
            }

            try
            {
                bool verticalText = false;
                int charIndex = 0;

                if (currentTsukikage && currentText.StartsWith('{'))
                {
                    try
                    {
                        GraphemeInfo? wordInfo = JsonSerializer.Deserialize<GraphemeInfo>(currentText);
                        Debug.Assert(wordInfo is not null);
                        currentText = wordInfo.Text;
                        verticalText = wordInfo.IsVertical;
                        charIndex = wordInfo.GraphemeStartIndex;
                    }
                    catch (JsonException)
                    {
                        LoggerManager.Logger.Debug("CopyFromWebSocket: Failed to deserialize WordInfo from SecretProject WebSocket text: {Text}", currentText);
                    }
                }

                Task processingTask = await Dispatcher.InvokeAsync(async () =>
                {
                    CoreConfigManager coreConfigManager = CoreConfigManager.Instance;
                    if (_cleanupTask is not null
                        || (currentTsukikage
                            ? !coreConfigManager.CaptureTextFromTsukikageWebsocket
                            : !coreConfigManager.CaptureTextFromWebSocket))
                    {
                        return;
                    }

                    ConfigManager configManager = ConfigManager.Instance;
                    WindowsUtils.LastWebSocketTextWasVertical = verticalText;
                    bool tsukikageTextNotHovered = charIndex is -1;
                    bool keepStats = !currentTsukikage || tsukikageTextNotHovered || !coreConfigManager.IgnoreHoveredTsukikageTextForStats;
                    bool copiedText = CopyText(currentText, currentTsukikage, keepStats)
                        && !FirstPopupWindow.MiningMode
                        && (currentTsukikage || configManager.AutoLookupFirstTermWhenTextIsCopiedFromWebSocket)
                        && (!configManager.AutoLookupFirstTermOnTextChangeOnlyWhenMainWindowIsMinimized || WindowState is WindowState.Minimized);

                    if (!copiedText)
                    {
                        return;
                    }

                    if (currentTsukikage)
                    {
                        if (tsukikageTextNotHovered)
                        {
                            return;
                        }

                        if (configManager.RequireLookupKeyPress && !configManager.LookupKeyKeyGesture.IsPressed())
                        {
                            _tsukikageLookupDelayTimer.Stop();
                            if (FirstPopupWindow.Opacity is not 0)
                            {
                                FirstPopupWindow.HidePopup();
                            }

                            return;
                        }
                    }

                    if (!PopupWindowUtils.TransparentDueToAutoLookup)
                    {
                        WinApi.SetTransparentStyle(FirstPopupWindow.WindowHandle);
                        PopupWindowUtils.TransparentDueToAutoLookup = true;
                    }

                    bool enableMiningMode = currentTsukikage && configManager.MiningModeMouseButton.IsPressed();
                    if (charIndex >= 0 && charIndex < MainTextBox.Text.Length)
                    {
                        if (!currentTsukikage || configManager.MainWindowLookupDelay is 0)
                        {
                            MoveWindowToScreen();
                            await FirstPopupWindow.LookupOnCharPosition(MainTextBox, charIndex, enableMiningMode, true, verticalText).ConfigureAwait(true);
                            if (configManager.AutoPauseOrResumeMpvOnHoverChange && FirstPopupWindow.Opacity is not 0)
                            {
                                MpvUtils.PausePlayback().SafeFireAndForget("Unexpected error while pausing playback");
                            }
                        }
                        else
                        {
                            InitDelayedLookup(charIndex);
                        }
                    }
                }, DispatcherPriority.Send).Task.ConfigureAwait(false);
                processingTask.SafeFireAndForget("Unexpected error while processing WebSocket text");
            }
            catch (Exception ex)
            {
                LoggerManager.Logger.Error(ex, "Unexpected error while processing WebSocket text");
            }
        }
    }

    private bool CopyText(string text, bool tsukikage, bool keepStats)
    {
        ConfigManager configManager = ConfigManager.Instance;
        if (text.Length is 0)
        {
            if (!configManager.AlwaysShowBacklog)
            {
                MainTextBox.Clear();
                UpdatePosition();
            }

            if (FirstPopupWindow is { MiningMode: false, Opacity: not 0 })
            {
                FirstPopupWindow.HidePopup();
                if (configManager.AutoPauseOrResumeMpvOnHoverChange)
                {
                    MpvUtils.ResumePlayback().SafeFireAndForget("Unexpected error while resuming playback");
                }
            }

            _lookupDelayTimer.IsEnabled = false;
            _tsukikageLookupDelayTimer.IsEnabled = false;

            return false;
        }

        if (configManager.OnlyCaptureTextWithJapaneseChars && !JapaneseUtils.ContainsJapaneseCharacters(text))
        {
            return false;
        }

        string sanitizedNewText = TextUtils.SanitizeText(text, tsukikage);
        if (sanitizedNewText.Length is 0)
        {
            return false;
        }

        if (configManager.MaxTextLengthToCapture > 0 && sanitizedNewText.Length > configManager.MaxTextLengthToCapture)
        {
            return false;
        }

        string previousText = BacklogUtils.LastItem ?? MainTextBox.Text;
        bool sameText = sanitizedNewText == previousText;
        if (configManager.DiscardIdenticalText && sameText)
        {
            if (configManager.MergeSequentialTextsWhenTheyMatch)
            {
                s_lastTextCopyTimestamp = Stopwatch.GetTimestamp();
            }

            if (MainTextBox.Text != sanitizedNewText)
            {
                _lookupDelayTimer.IsEnabled = false;
                _tsukikageLookupDelayTimer.IsEnabled = false;
                MainTextBox.Text = previousText;
                MainTextBox.Foreground = configManager.MainWindowTextColor;
                UpdatePosition();
            }

            return configManager.AutoLookupFirstTermWhenTextIsCopiedFromWebSocket || configManager.AutoLookupFirstTermWhenTextIsCopiedFromClipboard || tsukikage;
        }

        if (configManager.DiscardIdenticalTextAllBacklog && BacklogUtils.BacklogContains(sanitizedNewText))
        {
            if (configManager.MergeSequentialTextsWhenTheyMatch)
            {
                s_lastTextCopyTimestamp = Stopwatch.GetTimestamp();
            }

            if (MainTextBox.Text != sanitizedNewText)
            {
                _lookupDelayTimer.IsEnabled = false;
                _tsukikageLookupDelayTimer.IsEnabled = false;
                MainTextBox.Text = sanitizedNewText;
                MainTextBox.Foreground = configManager.MainWindowTextColor;
                UpdatePosition();
            }

            return configManager.AutoLookupFirstTermWhenTextIsCopiedFromWebSocket || configManager.AutoLookupFirstTermWhenTextIsCopiedFromClipboard || tsukikage;
        }

        bool mergeTexts = false;
        string? subsequentText = null;
        string? mergedText = null;
        if (configManager.MergeSequentialTextsWhenTheyMatch)
        {
            mergeTexts = (configManager.MaxDelayBetweenCopiesForMergingMatchingSequentialTextsInMilliseconds is 0
                          || Stopwatch.GetElapsedTime(s_lastTextCopyTimestamp).TotalMilliseconds <= configManager.MaxDelayBetweenCopiesForMergingMatchingSequentialTextsInMilliseconds)
                            && previousText.Length > 0;

            s_lastTextCopyTimestamp = Stopwatch.GetTimestamp();

            if (mergeTexts)
            {
                if (!configManager.DiscardIdenticalText && sameText)
                {
                    if (MainTextBox.Text != sanitizedNewText)
                    {
                        _lookupDelayTimer.IsEnabled = false;
                        _tsukikageLookupDelayTimer.IsEnabled = false;
                        MainTextBox.Text = sanitizedNewText;
                        MainTextBox.Foreground = configManager.MainWindowTextColor;
                        UpdatePosition();
                    }

                    Debug.Assert(MainTextBox.Text.Length > 0);
                    return configManager.AutoLookupFirstTermWhenTextIsCopiedFromWebSocket || configManager.AutoLookupFirstTermWhenTextIsCopiedFromClipboard || tsukikage;
                }

                if (!configManager.AllowPartialMatchingForTextMerge)
                {
                    if (sanitizedNewText.AsSpan().StartsWith(previousText, StringComparison.Ordinal))
                    {
                        subsequentText = sanitizedNewText[previousText.Length..];
                    }
                }
                else
                {
                    int startIndex = Math.Max(previousText.Length - sanitizedNewText.Length, 0);
                    for (int i = startIndex; i < previousText.Length; i++)
                    {
                        ReadOnlySpan<char> sanitizedNewTextSpan = sanitizedNewText.AsSpan();
                        ReadOnlySpan<char> previousTextSlice = previousText.AsSpan(i);
                        if (sanitizedNewTextSpan.StartsWith(previousTextSlice, StringComparison.Ordinal))
                        {
                            subsequentText = sanitizedNewTextSpan.Length == previousTextSlice.Length
                                ? null
                                : sanitizedNewText[(previousText.Length - i)..];

                            break;
                        }
                    }
                }
            }
        }

        _lookupDelayTimer.IsEnabled = false;
        _tsukikageLookupDelayTimer.IsEnabled = false;
        bool backlogActive = configManager.MaxBacklogCapacity is not 0;
        mergeTexts = mergeTexts && subsequentText is not null;
        bool notMinimized = WindowState is not WindowState.Minimized;
        bool countStats = keepStats && (!configManager.StopIncreasingTimeAndCharStatsWhenMinimized || notMinimized);
        int characterCount = 0;
        int characterCountWithPunctuation = 0;
        int characterCountWithoutPunctuation = 0;
        if (countStats)
        {
            string textForStats = subsequentText ?? sanitizedNewText;
            if (backlogActive)
            {
                JapaneseUtils.GetGraphemeCounts(textForStats, out characterCountWithPunctuation, out characterCountWithoutPunctuation);
                characterCount = configManager.StripPunctuationBeforeCalculatingCharacterCount
                    ? characterCountWithoutPunctuation
                    : characterCountWithPunctuation;
            }
            else
            {
                characterCount = configManager.StripPunctuationBeforeCalculatingCharacterCount
                    ? JapaneseUtils.GetGraphemeCountWithoutPunctuation(textForStats)
                    : textForStats.GetGraphemeCount();
            }
        }

        bool doNotShowAllBacklog = !backlogActive || !configManager.AlwaysShowBacklog;
        if (mergeTexts)
        {
            Debug.Assert(subsequentText is not null);
            if (doNotShowAllBacklog && MainTextBox.Text != previousText)
            {
                MainTextBox.Text = previousText;
            }

            MainTextBox.AppendText(subsequentText);
            UpdatePosition();

            mergedText = previousText + subsequentText;
            if (backlogActive && keepStats)
            {
                BacklogUtils.ReplaceLastBacklogText(mergedText, characterCountWithPunctuation, characterCountWithoutPunctuation);
            }
        }
        else
        {
            if (doNotShowAllBacklog)
            {
                MainTextBox.Text = sanitizedNewText;

                Debug.Assert(MainTextBox.Text.Length > 0);
                if (backlogActive && keepStats)
                {
                    BacklogUtils.AddToBacklog(sanitizedNewText, characterCountWithPunctuation, characterCountWithoutPunctuation, countStats);
                }
            }
            else if (keepStats)
            {
                BacklogUtils.AddToBacklogShowAllBacklog(sanitizedNewText, characterCountWithPunctuation, characterCountWithoutPunctuation, countStats);
            }
        }

        MainTextBox.Foreground = configManager.MainWindowTextColor;

        if (!mergeTexts && SizeToContent is SizeToContent.Manual && notMinimized
                        && (configManager.MainWindowDynamicHeight || configManager.MainWindowDynamicWidth))
        {
            SetSizeToContent(configManager.MainWindowDynamicWidth, configManager.MainWindowDynamicHeight, configManager.MainWindowMaxDynamicWidth, configManager.MainWindowMaxDynamicHeight, configManager.MainWindowMinDynamicWidth, configManager.MainWindowMinDynamicHeight, configManager.MainWindowWidth, configManager.MainWindowHeight);
        }

        TitleBarContextMenu.IsOpen = false;
        MainTextBoxContextMenu.IsOpen = false;

        if (configManager.HidePopupsOnTextChange
            && FirstPopupWindow.Opacity is not 0
            && (!sameText || (PopupWindowUtils.PopupWindows[1]?.Opacity ?? 0) is not 0))
        {
            PopupWindowUtils.HidePopups(0);
        }

        UpdatePosition();
        if (notMinimized)
        {
            if (configManager.AlwaysOnTop && FirstPopupWindow.Opacity is 0)
            {
                WinApi.BringToFront(WindowHandle);
            }
        }

        if (countStats)
        {
            StatsUtils.SetIdleTimeTimerInterval(mergedText?.Length ?? sanitizedNewText.Length);
            StatsUtils.StartTimeStatStopWatch(true);

            if (characterCount > 0)
            {
                StatsUtils.IncrementStat(StatType.Characters, characterCount);

                if (!mergeTexts)
                {
                    StatsUtils.IncrementStat(StatType.Lines);
                }
            }
        }

        if (configManager.TextToSpeechOnTextChange && SpeechSynthesisUtils.InstalledVoiceWithHighestPriority is not null)
        {
            SpeechSynthesisUtils.TextToSpeech(SpeechSynthesisUtils.InstalledVoiceWithHighestPriority, sanitizedNewText, AudioUtils.StartAudioRequest()).SafeFireAndForget("TextToSpeech failed");
        }

        Debug.Assert(MainTextBox.Text.Length > 0);
        return true;
    }

    public void BringToFront()
    {
        if (ConfigManager.Instance.AlwaysOnTop)
        {
            BringToFrontWithoutAlwaysOnTopCheck();
        }
    }

    private void BringToFrontWithoutAlwaysOnTopCheck()
    {
        if (FirstPopupWindow.Opacity is 0
            && !ManageDictionariesWindow.IsItVisible()
            && !ManageFrequenciesWindow.IsItVisible()
            && !ManageAudioSourcesWindow.IsItVisible()
            && !AddNameWindow.IsItVisible()
            && !AddWordWindow.IsItVisible()
            && !PreferencesWindow.IsItVisible()
            && !StatsWindow.IsItVisible()
            && !MainTextBoxContextMenu.IsVisible
            && !TitleBarContextMenu.IsVisible)
        {
            WinApi.BringToFront(WindowHandle);
        }
    }

    public async Task ClipboardChanged()
    {
        bool gotTextFromClipboard = await CopyFromClipboard().ConfigureAwait(true);

        ConfigManager configManager = ConfigManager.Instance;
        if (gotTextFromClipboard
            && configManager.AutoLookupFirstTermWhenTextIsCopiedFromClipboard
            && (!configManager.AutoLookupFirstTermOnTextChangeOnlyWhenMainWindowIsMinimized
                || WindowState is WindowState.Minimized))
        {
            if (configManager.AutoPauseOrResumeMpvOnHoverChange && !IsMouseOver)
            {
                await MpvUtils.PausePlayback().ConfigureAwait(true);
            }

            MoveWindowToScreen();
            await FirstPopupWindow.LookupOnCharPosition(MainTextBox, 0, true, true, false).ConfigureAwait(false);
        }
    }

    private Task HandleMouseMove(MouseEventArgs e)
    {
        ConfigManager configManager = ConfigManager.Instance;
        if (configManager.InactiveLookupMode
               || configManager.LookupOnSelectOnly
               || configManager.LookupOnMouseClickOnly
               || e.LeftButton is MouseButtonState.Pressed
               || MainTextBoxContextMenu.IsVisible
               || TitleBarContextMenu.IsVisible
               || FontSizeSlider.IsVisible
               || OpacitySlider.IsVisible
               || FirstPopupWindow.MiningMode
               || (!configManager.TextBoxIsReadOnly && _input?.ImeState is InputMethodState.On)
               || (configManager.RequireLookupKeyPress && !configManager.LookupKeyKeyGesture.IsPressed()))
        {
            return Task.CompletedTask;
        }

        if (PopupWindowUtils.TransparentDueToAutoLookup)
        {
            WinApi.UnsetTransparentStyle(FirstPopupWindow.WindowHandle);
            PopupWindowUtils.TransparentDueToAutoLookup = false;
        }

        if (configManager.MainWindowLookupDelay is 0)
        {
            return FirstPopupWindow.LookupOnMouseMoveOrClick(MainTextBox, false);
        }

        InitDelayedLookup();
        return Task.CompletedTask;
    }

    private void InitDelayedLookup(int charPosition)
    {
        charPosition = JapaneseUtils.GetLookupStartPosition(MainTextBox.Text, charPosition);
        if (charPosition != _lastCharPosition)
        {
            _tsukikageLookupDelayTimer.IsEnabled = false;
            _lastCharPosition = charPosition;
            _tsukikageLookupDelayTimer.Interval = TimeSpan.FromMilliseconds(ConfigManager.Instance.MainWindowLookupDelay);
            _tsukikageLookupDelayTimer.IsEnabled = true;
        }
        else if (FirstPopupWindow.Opacity is 0 && !_tsukikageLookupDelayTimer.IsEnabled)
        {
            _tsukikageLookupDelayTimer.Interval = TimeSpan.FromMilliseconds(ConfigManager.Instance.MainWindowLookupDelay);
            _tsukikageLookupDelayTimer.IsEnabled = true;
        }
    }

    private void InitDelayedLookup()
    {
        int charPosition = MainTextBox.GetCharacterIndexFromPoint(Mouse.GetPosition(MainTextBox), false);
        if (charPosition < 0)
        {
            _lookupDelayTimer.IsEnabled = false;
            _lastCharPosition = charPosition;
            FirstPopupWindow.HidePopup();
            return;
        }

        charPosition = JapaneseUtils.GetLookupStartPosition(MainTextBox.Text, charPosition);
        if (charPosition != _lastCharPosition)
        {
            _lookupDelayTimer.IsEnabled = false;
            _lastCharPosition = charPosition;
            _lookupDelayTimer.Interval = TimeSpan.FromMilliseconds(ConfigManager.Instance.MainWindowLookupDelay);
            _lookupDelayTimer.IsEnabled = true;
        }
        else if (FirstPopupWindow.Opacity is 0 && !_lookupDelayTimer.IsEnabled)
        {
            _lookupDelayTimer.Interval = TimeSpan.FromMilliseconds(ConfigManager.Instance.MainWindowLookupDelay);
            _lookupDelayTimer.IsEnabled = true;
        }
    }

    // ReSharper disable once AsyncVoidMethod
    private async void LookupDelayTimer_Elapsed(object? sender, EventArgs e)
    {
        _lookupDelayTimer.Stop();
        await HandleDelayedLookup().ConfigureAwait(false);
    }

    private async void TsukikageLookupDelayTimer_Elapsed(object? sender, EventArgs e)
    {
        _tsukikageLookupDelayTimer.Stop();
        await HandleDelayedLookupForTsukikage().ConfigureAwait(false);
    }

    private async Task HandleDelayedLookup()
    {
        ConfigManager configManager = ConfigManager.Instance;
        if (WindowState is WindowState.Minimized
            || MainTextBoxContextMenu.IsVisible
            || TitleBarContextMenu.IsVisible
            || (configManager.RequireLookupKeyPress && !configManager.LookupKeyKeyGesture.IsPressed()))
        {
            return;
        }

        int charPosition = MainTextBox.GetCharacterIndexFromPoint(Mouse.GetPosition(MainTextBox), false);
        if (charPosition < 0)
        {
            _lastCharPosition = charPosition;
            return;
        }

        charPosition = JapaneseUtils.GetLookupStartPosition(MainTextBox.Text, charPosition);
        if (charPosition == _lastCharPosition)
        {
            MoveWindowToScreen();
            await FirstPopupWindow.HandleDelayedLookup(MainTextBox, configManager.EnableMiningModeForDelayedLookups, charPosition).ConfigureAwait(true);
            if (configManager.AutoPauseOrResumeMpvOnHoverChange && FirstPopupWindow.Opacity is not 0)
            {
                await MpvUtils.PausePlayback().ConfigureAwait(false);
            }
        }
        else
        {
            _lastCharPosition = charPosition;
        }
    }

    private async Task HandleDelayedLookupForTsukikage()
    {
        ConfigManager configManager = ConfigManager.Instance;
        if (WindowState is WindowState.Minimized
            || MainTextBoxContextMenu.IsVisible
            || TitleBarContextMenu.IsVisible
            || (configManager.RequireLookupKeyPress && !configManager.LookupKeyKeyGesture.IsPressed()))
        {
            return;
        }

        int charPosition = _lastCharPosition;
        if (charPosition < 0)
        {
            return;
        }

        charPosition = JapaneseUtils.GetLookupStartPosition(MainTextBox.Text, charPosition);
        await FirstPopupWindow.LookupOnCharPosition(MainTextBox, charPosition, configManager.EnableMiningModeForDelayedLookups, true, WindowsUtils.LastWebSocketTextWasVertical).ConfigureAwait(false);
    }

    // ReSharper disable once AsyncVoidMethod
    private async void MainTextBox_MouseMove(object sender, MouseEventArgs e)
    {
        // WPF sometimes triggers MouseMove even when the mouse is outside the window.
        // In this state, IsMouseOver still returns true, which is likely a WPF bug.
        // During this time, e.GetPosition stops updating and always returns the same value.
        // To work around this, we check whether the position has actually changed to ensure MouseMove is being triggered correctly.
        Point position = e.GetPosition(MainTextBox);
        if (position != _lastMouseMovePosition)
        {
            _lastMouseMovePosition = position;
            await HandleMouseMove(e).ConfigureAwait(false);
        }
        else if (FirstPopupWindow is { Opacity: not 0, MiningMode: false })
        {
            FirstPopupWindow.HidePopup();
            ChangeVisibility();
        }
    }

    private void MainTextBox_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            if (e.Delta > 0)
            {
                FontSizeSlider.Value += 5;
            }

            else if (e.Delta < 0)
            {
                FontSizeSlider.Value -= 5;
            }
        }

        else if (ConfigManager.Instance.SteppedBacklogWithMouseWheel)
        {
            if (e.Delta > 0)
            {
                BacklogUtils.ShowPreviousBacklogItem();
            }

            else if (e.Delta < 0)
            {
                BacklogUtils.ShowNextBacklogItem();
            }
        }

        else if (e.Delta > 0)
        {
            BacklogUtils.ShowAllBacklog();
        }
    }

    private void Button_MouseEnter(object sender, MouseEventArgs e)
    {
        ((TextBlock)sender).Foreground = Brushes.SteelBlue;
    }

    private void Button_MouseLeave(object sender, MouseEventArgs e)
    {
        ((TextBlock)sender).Foreground = Brushes.White;

        ConfigManager configManager = ConfigManager.Instance;
        if (!configManager.HideAllTitleBarButtonsWhenMouseIsNotOverTitleBar
            || FontSizeSlider.IsVisible
            || OpacitySlider.IsVisible)
        {
            return;
        }

        HideTitleBarButtons();
    }

    private void OpacityButton_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton is MouseButton.Left)
        {
            FontSizeSlider.Visibility = Visibility.Collapsed;

            if (OpacitySlider.Visibility is Visibility.Collapsed)
            {
                OpacitySlider.Visibility = Visibility.Visible;
                _ = OpacitySlider.Focus();
            }
            else
            {
                OpacitySlider.Visibility = Visibility.Collapsed;
                _ = MainTextBox.Focus();
            }
        }
        else if (e.ChangedButton is MouseButton.Right)
        {
            if (FirstPopupWindow.Opacity is not 0)
            {
                PopupWindowUtils.HidePopups(0);
            }
        }
    }

    private void FontSizeButton_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton is MouseButton.Left)
        {
            OpacitySlider.Visibility = Visibility.Collapsed;

            if (FontSizeSlider.Visibility is Visibility.Collapsed)
            {
                FontSizeSlider.Visibility = Visibility.Visible;
                _ = FontSizeSlider.Focus();
            }
            else
            {
                FontSizeSlider.Visibility = Visibility.Collapsed;
                _ = MainTextBox.Focus();
            }
        }
        else if (e.ChangedButton is MouseButton.Right)
        {
            if (FirstPopupWindow.Opacity is not 0)
            {
                PopupWindowUtils.HidePopups(0);
            }
        }
    }

    // ReSharper disable once AsyncVoidMethod
    private async void MainWindow_Closing(object sender, CancelEventArgs e)
    {
        e.Cancel = true;

        if (!s_closingEventStarted.TrySetTrue())
        {
            return;
        }

        FirstPopupWindow.HidePopup();
        FirstPopupWindow.Hide();
        Hide();
        await HandleAppClosing().ConfigureAwait(true);
        Application.Current.Shutdown();
    }

    public Task HandleAppClosing()
    {
        return _cleanupTask ??= CleanUp();
    }

    private async Task CleanUp()
    {
        LLMWindow.CloseIfOpen();
        SystemEvents.DisplaySettingsChanged -= DisplaySettingsChanged;
        WinApi.UnsubscribeFromWndProc(this);

        // ReSharper disable once UseAwaitUsing
        using (SqliteConnection connection = ConfigDBManager.CreateReadWriteDBConnection())
        {
            ConfigManager.Instance.SaveBeforeClosing(connection);
            StatsUtils.UpdateTimeStats(restartStopWatch: false);
            StatsDBUtils.UpdateLifetimeStats(connection);
            StatsDBUtils.UpdateProfileLifetimeStats(connection);
            ConfigDBManager.AnalyzeAndVacuum(connection, WindowsUtils.JLVersion);
        }

        BacklogUtils.StopBacklogTimer();
        await SpeechSynthesisUtils.StopSpeechAndDisposeResources().ConfigureAwait(false);
        await WebSocketUtils.DisconnectFromAllWebSocketConnections().ConfigureAwait(false);
        await WebSocketUtils.DisconnectFromTsukikageWebSocketConnection().ConfigureAwait(false);
        await BacklogUtils.WriteBacklog().ConfigureAwait(false);

        DBUtils.SendOptimizePragmaToAllDBs();
        SqliteConnection.ClearAllPools();
    }

    private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        Background.Opacity = OpacitySlider.Value / 100;
    }

    private void FontSizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        MainTextBox.FontSize = FontSizeSlider.Value;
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
        CoreConfigManager coreConfigManager = CoreConfigManager.Instance;
        if (keyGesture.IsEqual(configManager.DisableHotkeysKeyGesture))
        {
            HandleDisableHotkeysToggle();
        }

        else if (keyGesture.IsEqual(configManager.SteppedBacklogBackwardsKeyGesture))
        {
            BacklogUtils.ShowPreviousBacklogItem();
        }

        else if (keyGesture.IsEqual(configManager.SteppedBacklogForwardsKeyGesture))
        {
            BacklogUtils.ShowNextBacklogItem();
        }

        else if (keyGesture.IsEqual(configManager.ShowPreferencesWindowKeyGesture))
        {
            if (PreferencesMenuItem.IsEnabled)
            {
                WindowsUtils.ShowPreferencesWindow();
            }
        }

        else if (keyGesture.IsEqual(configManager.MousePassThroughModeKeyGesture))
        {
            HandlePassThroughKeyGesture();
        }

        else if (keyGesture.IsEqual(configManager.KanjiModeKeyGesture))
        {
            coreConfigManager.LookupCategory = coreConfigManager.LookupCategory is LookupCategory.Kanji
                ? LookupCategory.All
                : LookupCategory.Kanji;
        }

        else if (keyGesture.IsEqual(configManager.NameModeKeyGesture))
        {
            coreConfigManager.LookupCategory = coreConfigManager.LookupCategory is LookupCategory.Name
                ? LookupCategory.All
                : LookupCategory.Name;
        }

        else if (keyGesture.IsEqual(configManager.WordModeKeyGesture))
        {
            coreConfigManager.LookupCategory = coreConfigManager.LookupCategory is LookupCategory.Word
                ? LookupCategory.All
                : LookupCategory.Word;
        }

        else if (keyGesture.IsEqual(configManager.OtherModeKeyGesture))
        {
            coreConfigManager.LookupCategory = coreConfigManager.LookupCategory is LookupCategory.Other
                ? LookupCategory.All
                : LookupCategory.Other;
        }

        else if (keyGesture.IsEqual(configManager.AllModeKeyGesture))
        {
            coreConfigManager.LookupCategory = LookupCategory.All;
        }

        else if (keyGesture.IsEqual(configManager.ShowAddNameWindowKeyGesture))
        {
            HandleShowAddNameWindow();
        }

        else if (keyGesture.IsEqual(configManager.ShowAddWordWindowKeyGesture))
        {
            HandleShowAddWordWindow();
        }

        else if (keyGesture.IsEqual(configManager.ShowManageDictionariesWindowKeyGesture))
        {
            if (DictUtils.DictsReady && DictUtils.Dicts.Values.All(static dict => !dict.Updating))
            {
                return WindowsUtils.ShowManageDictionariesWindow();
            }
        }

        else if (keyGesture.IsEqual(configManager.ShowManageFrequenciesWindowKeyGesture))
        {
            if (FreqUtils.FreqsReady)
            {
                return WindowsUtils.ShowManageFrequenciesWindow();
            }
        }

        else if (keyGesture.IsEqual(configManager.SearchWithBrowserKeyGesture))
        {
            WindowsUtils.SearchWithBrowser(MainTextBox.SelectedText);
        }

        else if (keyGesture.IsEqual(configManager.SearchWithAnkiConnectKeyGesture))
        {
            return WindowsUtils.SearchWithAnkiConnect(MainTextBox.SelectedText);
        }

        else if (keyGesture.IsEqual(configManager.InactiveLookupModeKeyGesture))
        {
            configManager.InactiveLookupMode = !configManager.InactiveLookupMode;
        }

        else if (keyGesture.IsEqual(configManager.MotivationKeyGesture))
        {
            return WindowsAudioUtils.Motivate();
        }

        else if (keyGesture.IsEqual(configManager.ShowStatsKeyGesture))
        {
            WindowsUtils.ShowStatsWindow();
        }

        else if (keyGesture.IsEqual(configManager.ShowManageAudioSourcesWindowKeyGesture))
        {
            return WindowsUtils.ShowManageAudioSourcesWindow();
        }

        else if (keyGesture.IsEqual(configManager.AlwaysOnTopKeyGesture))
        {
            configManager.AlwaysOnTop = !configManager.AlwaysOnTop;
            Topmost = configManager.AlwaysOnTop;
        }

        else if (keyGesture.IsEqual(configManager.CaptureTextFromClipboardKeyGesture))
        {
            HandleClipboardCaptureToggle();
        }

        else if (keyGesture.IsEqual(configManager.CaptureTextFromWebSocketKeyGesture))
        {
            return HandleWebSocketCaptureToggle();
        }

        else if (keyGesture.IsEqual(configManager.ReconnectToWebSocketServerKeyGesture))
        {
            HandleReconnectToWebSocket();
        }

        else if (keyGesture.IsEqual(configManager.CaptureTextFromTsukikageWebSocketKeyGesture))
        {
            return HandleTsukikageWebSocketCaptureToggle();
        }

        else if (keyGesture.IsEqual(configManager.ReconnectToTsukikageWebSocketKeyGesture))
        {
            HandleReconnectToTsukikageWebSocket();
        }

        else if (keyGesture.IsEqual(configManager.TextBoxIsReadOnlyKeyGesture))
        {
            HandleTextBoxReadOnlyToggle();
        }

        else if (keyGesture.IsEqual(configManager.DeleteCurrentLineKeyGesture))
        {
            BacklogUtils.DeleteCurrentLine();
        }

        else if (keyGesture.IsEqual(configManager.ToggleMinimizedStateKeyGesture))
        {
            HandleToggleMinimizedState();
        }

        else if (keyGesture.IsEqual(configManager.SelectedTextToSpeechKeyGesture))
        {
            return HandleSelectedTextToSpeech();
        }

        else if (keyGesture.IsEqual(configManager.MoveCaretLeftKeyGesture))
        {
            EditingCommands.MoveLeftByCharacter.Execute(null, MainTextBox);
        }

        else if (keyGesture.IsEqual(configManager.MoveCaretRightKeyGesture))
        {
            EditingCommands.MoveRightByCharacter.Execute(null, MainTextBox);
        }

        else if (keyGesture.IsEqual(configManager.MoveCaretUpKeyGesture))
        {
            EditingCommands.MoveUpByLine.Execute(null, MainTextBox);
        }

        else if (keyGesture.IsEqual(configManager.MoveCaretDownKeyGesture))
        {
            EditingCommands.MoveDownByLine.Execute(null, MainTextBox);
        }

        else if (keyGesture.IsEqual(configManager.LookupTermAtCaretIndexKeyGesture))
        {
            return HandleLookupTermAtCaret();
        }

        else if (keyGesture.IsEqual(configManager.LookupFirstTermKeyGesture))
        {
            return HandleLookupFirstTerm();
        }

        else if (keyGesture.IsEqual(configManager.LookupSelectedTextKeyGesture))
        {
            return FirstPopupWindow.LookupOnSelect(MainTextBox);
        }

        else if (keyGesture.IsEqual(configManager.ToggleAlwaysShowMainTextBoxCaretKeyGesture))
        {
            configManager.AlwaysShowMainTextBoxCaret = !configManager.AlwaysShowMainTextBoxCaret;
            MainTextBox.IsReadOnlyCaretVisible = configManager.AlwaysShowMainTextBoxCaret;
        }

        else if (keyGesture.IsEqual(configManager.ScrollUpKeyGesture))
        {
            MainTextBox.LineUp();
        }

        else if (keyGesture.IsEqual(configManager.ScrollDownKeyGesture))
        {
            MainTextBox.LineDown();
        }

        else if (keyGesture.IsEqual(configManager.MakeMainWindowOpaqueKeyGesture))
        {
            OpacitySlider.Value = 100;
        }

        else if (keyGesture.IsEqual(configManager.BringMainWindowToTopKeyGesture))
        {
            BringToFrontWithoutAlwaysOnTopCheck();
        }

        else if (keyGesture.IsEqual(configManager.ToggleTextOnlyVisibleOnHoverKeyGesture))
        {
            configManager.TextOnlyVisibleOnHover = !configManager.TextOnlyVisibleOnHover;
            UpdateTextVisibility(IsMouseOver || PreferencesWindow.IsItVisible());
        }

        else if (keyGesture.IsEqual(configManager.OpenLastCreatedNoteInAnkiKeyGesture))
        {
            return WindowsUtils.OpenLastestNoteInAnki();
        }

        else if (keyGesture.IsEqual(KeyGestureUtils.CtrlCKeyGesture))
        {
            if (MainTextBox.SelectedText.Length > 0)
            {
                return WindowsUtils.CopyTextToClipboard(MainTextBox.SelectedText);
            }
        }

        else if (keyGesture.IsEqual(KeyGestureUtils.AltF4KeyGesture))
        {
            Close();
        }

        return Task.CompletedTask;
    }

    public void HandleDisableHotkeysToggle()
    {
        ConfigManager configManager = ConfigManager.Instance;
        configManager.DisableHotkeys = !configManager.DisableHotkeys;

        if (configManager.GlobalHotKeys)
        {
            if (configManager.DisableHotkeys)
            {
                int disableHotkeysKeyGestureId = KeyGestureUtils.GlobalKeyGestureNameToKeyGestureDict.IndexOf(nameof(configManager.DisableHotkeysKeyGesture));
                if (disableHotkeysKeyGestureId >= 0)
                {
                    WinApi.UnregisterAllGlobalHotKeys(WindowHandle, disableHotkeysKeyGestureId);
                }
                else
                {
                    WinApi.UnregisterAllGlobalHotKeys(WindowHandle);
                }
            }
            else
            {
                WinApi.RegisterAllGlobalHotKeys(WindowHandle);
            }
        }
    }

    private void HandleShowAddNameWindow()
    {
        bool customNameDictReady = DictUtils.SingleDictTypeDicts.TryGetValue(DictType.CustomNameDictionary, out Dict? customNameDict) && customNameDict.Ready;
        bool profileCustomNameDictReady = DictUtils.SingleDictTypeDicts.TryGetValue(DictType.ProfileCustomNameDictionary, out Dict? profileCustomNameDict) && profileCustomNameDict.Ready;
        if (customNameDictReady && profileCustomNameDictReady)
        {
            ShowAddNameWindow();
        }
    }

    private void HandleShowAddWordWindow()
    {
        bool customWordDictReady = DictUtils.SingleDictTypeDicts.TryGetValue(DictType.CustomWordDictionary, out Dict? customWordDict) && customWordDict.Ready;
        bool profileCustomWordDictReady = DictUtils.SingleDictTypeDicts.TryGetValue(DictType.ProfileCustomWordDictionary, out Dict? profileCustomWordDict) && profileCustomWordDict.Ready;
        if (customWordDictReady && profileCustomWordDictReady)
        {
            ShowAddWordWindow();
        }
    }

    private void HandleClipboardCaptureToggle()
    {
        ConfigManager configManager = ConfigManager.Instance;
        CoreConfigManager coreConfigManager = CoreConfigManager.Instance;
        coreConfigManager.CaptureTextFromClipboard = !coreConfigManager.CaptureTextFromClipboard;

        if (coreConfigManager.CaptureTextFromClipboard)
        {
            WinApi.SubscribeToClipboardChanged(WindowHandle);
        }
        else
        {
            WinApi.UnsubscribeFromClipboardChanged(WindowHandle);
        }

        if (coreConfigManager is { CaptureTextFromTsukikageWebsocket: false, CaptureTextFromWebSocket: false, CaptureTextFromClipboard: false })
        {
            StatsUtils.StopTimeStatStopWatch();
        }
        else if (!configManager.StopIncreasingTimeAndCharStatsWhenMinimized || WindowState is not WindowState.Minimized)
        {
            StatsUtils.StartTimeStatStopWatch();
        }
    }

    private Task HandleWebSocketCaptureToggle()
    {
        ConfigManager configManager = ConfigManager.Instance;
        CoreConfigManager coreConfigManager = CoreConfigManager.Instance;
        coreConfigManager.CaptureTextFromWebSocket = !coreConfigManager.CaptureTextFromWebSocket;

        if (coreConfigManager is { CaptureTextFromTsukikageWebsocket: false, CaptureTextFromWebSocket: false, CaptureTextFromClipboard: false })
        {
            StatsUtils.StopTimeStatStopWatch();
        }
        else if (!configManager.StopIncreasingTimeAndCharStatsWhenMinimized || WindowState is not WindowState.Minimized)
        {
            StatsUtils.StartTimeStatStopWatch();
        }

        if (coreConfigManager.CaptureTextFromWebSocket)
        {
            WebSocketUtils.ConnectToAllWebSockets();
            return Task.CompletedTask;
        }

        return WebSocketUtils.DisconnectFromAllWebSocketConnections();
    }

    private Task HandleTsukikageWebSocketCaptureToggle()
    {
        ConfigManager configManager = ConfigManager.Instance;
        CoreConfigManager coreConfigManager = CoreConfigManager.Instance;
        coreConfigManager.CaptureTextFromTsukikageWebsocket = !coreConfigManager.CaptureTextFromTsukikageWebsocket;

        if (coreConfigManager is { CaptureTextFromTsukikageWebsocket: false, CaptureTextFromWebSocket: false, CaptureTextFromClipboard: false })
        {
            StatsUtils.StopTimeStatStopWatch();
        }
        else if (!configManager.StopIncreasingTimeAndCharStatsWhenMinimized || WindowState is not WindowState.Minimized)
        {
            StatsUtils.StartTimeStatStopWatch();
        }

        if (coreConfigManager.CaptureTextFromTsukikageWebsocket)
        {
            WebSocketUtils.ConnectToTsukikageWebSocket();
            return Task.CompletedTask;
        }

        return WebSocketUtils.DisconnectFromTsukikageWebSocketConnection();
    }

    private void HandleReconnectToWebSocket()
    {
        ConfigManager configManager = ConfigManager.Instance;
        CoreConfigManager.Instance.CaptureTextFromWebSocket = true;

        WebSocketUtils.ConnectToAllWebSockets();
        if (!configManager.StopIncreasingTimeAndCharStatsWhenMinimized || WindowState is not WindowState.Minimized)
        {
            StatsUtils.StartTimeStatStopWatch(true);
        }
    }

    private void HandleReconnectToTsukikageWebSocket()
    {
        ConfigManager configManager = ConfigManager.Instance;
        CoreConfigManager.Instance.CaptureTextFromTsukikageWebsocket = true;

        WebSocketUtils.ConnectToTsukikageWebSocket();
        if (!configManager.StopIncreasingTimeAndCharStatsWhenMinimized || WindowState is not WindowState.Minimized)
        {
            StatsUtils.StartTimeStatStopWatch(true);
        }
    }

    private void HandleTextBoxReadOnlyToggle()
    {
        ConfigManager configManager = ConfigManager.Instance;
        configManager.TextBoxIsReadOnly = !configManager.TextBoxIsReadOnly;
        MainTextBox.SetIsReadOnly(configManager.TextBoxIsReadOnly);
    }

    private void HandleToggleMinimizedState()
    {
        ConfigManager configManager = ConfigManager.Instance;
        if (FirstPopupWindow.Opacity is not 0)
        {
            PopupWindowUtils.HidePopups(0);
        }

        if (configManager.Focusable)
        {
            WindowState = WindowState is WindowState.Minimized
                ? WindowState.Normal
                : WindowState.Minimized;
        }
        else
        {
            if (WindowState is WindowState.Minimized)
            {
                WinApi.ActivateWindow(FirstPopupWindow.WindowHandle);
                WinApi.RestoreWindow(WindowHandle);
            }
            else
            {
                WinApi.MinimizeWindow(WindowHandle);
                if (configManager.AutoPauseOrResumeMpvOnHoverChange)
                {
                    MpvUtils.ResumePlayback().SafeFireAndForget("Unexpected error while resuming playback");
                }
            }
        }
    }

    private Task HandleSelectedTextToSpeech()
    {
        if (SpeechSynthesisUtils.InstalledVoiceWithHighestPriority is not null)
        {
            string selectedText = MainTextBox.SelectionLength > 0
                    ? MainTextBox.SelectedText
                    : MainTextBox.Text;

            if (selectedText.Length > 0)
            {
                return SpeechSynthesisUtils.TextToSpeech(SpeechSynthesisUtils.InstalledVoiceWithHighestPriority, selectedText, AudioUtils.StartAudioRequest());
            }
        }
        return Task.CompletedTask;
    }

    private Task HandleLookupTermAtCaret()
    {
        ConfigManager configManager = ConfigManager.Instance;
        string text = MainTextBox.Text;
        if (text.Length > 0)
        {
            if (configManager.LookupOnSelectOnly && MainTextBox.SelectionLength > 0 && MainTextBox.SelectionStart == MainTextBox.CaretIndex)
            {
                if (configManager.AutoPauseOrResumeMpvOnHoverChange && !IsMouseOver)
                {
                    MpvUtils.PausePlayback().SafeFireAndForget("Unexpected error while pausing playback");
                }
                return FirstPopupWindow.LookupOnSelect(MainTextBox);
            }

            if (text.Length > MainTextBox.CaretIndex)
            {
                if (configManager.AutoPauseOrResumeMpvOnHoverChange && !IsMouseOver)
                {
                    MpvUtils.PausePlayback().SafeFireAndForget("Unexpected error while pausing playback");
                }
                MoveWindowToScreen();
                return FirstPopupWindow.LookupOnCharPosition(MainTextBox, MainTextBox.CaretIndex, true, true, false);
            }
        }
        return Task.CompletedTask;
    }

    private Task HandleLookupFirstTerm()
    {
        if (MainTextBox.Text.Length > 0)
        {
            MoveWindowToScreen();
            return FirstPopupWindow.LookupOnCharPosition(MainTextBox, 0, true, true, false);
        }
        return Task.CompletedTask;
    }


    private void ShowTitleBarButtons()
    {
        OpacityButton.Visibility = Visibility.Visible;
        FontSizeButton.Visibility = Visibility.Visible;
        MinimizeButton.Visibility = Visibility.Visible;
        CloseButton.Visibility = Visibility.Visible;
    }

    private void HideTitleBarButtons()
    {
        OpacityButton.Visibility = Visibility.Collapsed;
        FontSizeButton.Visibility = Visibility.Collapsed;
        MinimizeButton.Visibility = Visibility.Collapsed;
        CloseButton.Visibility = Visibility.Collapsed;
    }

    public void ChangeVisibilityOfTitleBarButtons()
    {
        ConfigManager configManager = ConfigManager.Instance;
        if (configManager.HideAllTitleBarButtonsWhenMouseIsNotOverTitleBar)
        {
            if (TitleBar.IsMouseOver
                || FontSizeButton.IsMouseOver
                || OpacityButton.IsMouseOver
                || MinimizeButton.IsMouseOver
                || CloseButton.IsMouseOver
                || FontSizeSlider.IsVisible
                || OpacitySlider.IsVisible)
            {
                ShowTitleBarButtons();
            }

            else
            {
                HideTitleBarButtons();
            }
        }

        else
        {
            ShowTitleBarButtons();
        }
    }

    private void CloseWindow(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void MinimizeWindow(object sender, RoutedEventArgs e)
    {
        OpacitySlider.Visibility = Visibility.Collapsed;
        FontSizeSlider.Visibility = Visibility.Collapsed;

        ConfigManager configManager = ConfigManager.Instance;
        if (configManager.Focusable)
        {
            WindowState = WindowState.Minimized;
        }
        else
        {
            WinApi.MinimizeWindow(WindowHandle);
        }

        if (configManager.AutoPauseOrResumeMpvOnHoverChange)
        {
            MpvUtils.ResumePlayback().SafeFireAndForget("Unexpected error while resuming playback");
        }
    }

    private void AddName(object sender, RoutedEventArgs e)
    {
        ShowAddNameWindow();
    }

    public void ShowAddNameWindow()
    {
        string? text = MainTextBox.SelectionLength > 0
            ? MainTextBox.SelectedText
            : MainTextBox.GetCharacterIndexFromPoint(Mouse.GetPosition(MainTextBox), false) >= 0
              || (FirstPopupWindow.LastSelectedText is not null
                  && MainTextBox.Text.AsSpan().StartsWith(FirstPopupWindow.LastSelectedText, StringComparison.Ordinal))
                ? FirstPopupWindow.LastSelectedText
                : null;

        string reading = "";

        if (text is not null && FirstPopupWindow.LastSelectedText is not null && text == FirstPopupWindow.LastSelectedText)
        {
            string[]? readings = FirstPopupWindow.LastLookupResults[0].Readings;
            reading = readings?.Length is 1
                ? readings[0]
                : "";
        }

        if (reading == text)
        {
            reading = "";
        }

        WindowsUtils.ShowAddNameWindow(this, text, reading);
    }

    private void AddWord(object sender, RoutedEventArgs e)
    {
        ShowAddWordWindow();
    }

    public void ShowAddWordWindow()
    {
        string? text = MainTextBox.SelectionLength > 0
            ? MainTextBox.SelectedText
            : MainTextBox.GetCharacterIndexFromPoint(Mouse.GetPosition(MainTextBox), false) >= 0
              || (FirstPopupWindow.LastSelectedText is not null
                  && MainTextBox.Text.AsSpan().StartsWith(FirstPopupWindow.LastSelectedText, StringComparison.Ordinal))
                ? FirstPopupWindow.LastSelectedText
                : null;

        WindowsUtils.ShowAddWordWindow(this, text);
    }

    private void ShowPreferences(object sender, RoutedEventArgs e)
    {
        WindowsUtils.ShowPreferencesWindow();
    }

    private async void SearchWithAnkiConnect(object sender, RoutedEventArgs e)
    {
        await SearchWithAnkiConnect().ConfigureAwait(false);
    }

    private string? GetTextForSearch()
    {
        return MainTextBox.SelectionLength > 0
            ? MainTextBox.SelectedText
            : MainTextBox.GetCharacterIndexFromPoint(Mouse.GetPosition(MainTextBox), false) >= 0
              || (FirstPopupWindow.LastSelectedText is not null
                  && MainTextBox.Text.AsSpan().StartsWith(FirstPopupWindow.LastSelectedText, StringComparison.Ordinal))
                ? FirstPopupWindow.LastSelectedText
                : null;
    }

    public void SearchWithBrowser()
    {
        WindowsUtils.SearchWithBrowser(GetTextForSearch());
    }

    private void SearchWithBrowser(object sender, RoutedEventArgs e)
    {
        SearchWithBrowser();
    }

    private async void ExplainUsage(object sender, RoutedEventArgs e)
    {
        if (ConfigManager.Instance.LLMIntegration && _usageExplanation is { } explanation)
        {
            await LLMWindow.Open().StartChat(explanation.Term, explanation.Prompt).ConfigureAwait(true);
        }
    }

    private void PrepareUsageExplanation(int charIndex, bool useSelection)
    {
        (int Start, int Length)? target = useSelection
            ? (MainTextBox.SelectionStart, MainTextBox.SelectionLength)
            : FirstPopupWindow.GetFirstMatchAt(MainTextBox, charIndex);

        ExplainUsageMenuItem.IsEnabled = target.HasValue;
        _usageExplanation = null;
        if (target is { } range)
        {
            string text = MainTextBox.Text;
            string term = text.AsSpan(range.Start, range.Length).Trim().ToString();
            string prompt = LLMPrompt.Format(ConfigManager.Instance.LLMExplainPrompt, text, range.Start, range.Length);
            _usageExplanation = (term, prompt);
        }
    }

    private void OpenLLMChats(object sender, RoutedEventArgs e)
    {
        if (ConfigManager.Instance.LLMIntegration)
        {
            _ = LLMWindow.Open();
        }
    }

    public Task SearchWithAnkiConnect()
    {
        return WindowsUtils.SearchWithAnkiConnect(GetTextForSearch());
    }

    // ReSharper disable once AsyncVoidMethod
    private async void ShowManageAudioSourcesWindow(object sender, RoutedEventArgs e)
    {
        await WindowsUtils.ShowManageAudioSourcesWindow().ConfigureAwait(false);
    }

    // ReSharper disable once AsyncVoidMethod
    private async void ShowManageDictionariesWindow(object sender, RoutedEventArgs e)
    {
        await WindowsUtils.ShowManageDictionariesWindow().ConfigureAwait(false);
    }

    // ReSharper disable once AsyncVoidMethod
    private async void ShowManageFrequenciesWindow(object sender, RoutedEventArgs e)
    {
        await WindowsUtils.ShowManageFrequenciesWindow().ConfigureAwait(false);
    }

    private void ShowStats(object sender, RoutedEventArgs e)
    {
        WindowsUtils.ShowStatsWindow();
    }

    private void OpacitySlider_LostMouseCapture(object sender, MouseEventArgs e)
    {
        OpacitySlider.Visibility = Visibility.Collapsed;

        if (!ConfigManager.Instance.HideAllTitleBarButtonsWhenMouseIsNotOverTitleBar || FontSizeSlider.IsVisible)
        {
            return;
        }

        HideTitleBarButtons();
    }

    private void OpacitySlider_LostFocus(object sender, RoutedEventArgs e)
    {
        OpacitySlider.Visibility = Visibility.Collapsed;

        if (!ConfigManager.Instance.HideAllTitleBarButtonsWhenMouseIsNotOverTitleBar || FontSizeSlider.IsVisible)
        {
            return;
        }

        HideTitleBarButtons();
    }

    private void FontSizeSlider_LostMouseCapture(object sender, MouseEventArgs e)
    {
        FontSizeSlider.Visibility = Visibility.Collapsed;

        if (!ConfigManager.Instance.HideAllTitleBarButtonsWhenMouseIsNotOverTitleBar || OpacitySlider.IsVisible)
        {
            return;
        }

        HideTitleBarButtons();
    }

    private void FontSizeSlider_LostFocus(object sender, RoutedEventArgs e)
    {
        FontSizeSlider.Visibility = Visibility.Collapsed;

        if (!ConfigManager.Instance.HideAllTitleBarButtonsWhenMouseIsNotOverTitleBar || OpacitySlider.IsVisible)
        {
            return;
        }

        HideTitleBarButtons();
    }

    private void MainWindow_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.PreviousSize.Width is not 0)
        {
            Size newSize = e.NewSize;
            ConfigManager configManager = ConfigManager.Instance;
            configManager.MainWindowWidth = newSize.Width;
            configManager.MainWindowHeight = newSize.Height;
        }
    }

    // ReSharper disable once AsyncVoidMethod
    private async void MainTextBox_PreviewMouseUp(object? sender, MouseButtonEventArgs e)
    {
        ConfigManager configManager = ConfigManager.Instance;
        if (configManager.InactiveLookupMode
            || (configManager.RequireLookupKeyPress && !configManager.LookupKeyKeyGesture.IsPressed())
            || ((!configManager.LookupOnSelectOnly || e.ChangedButton is not MouseButton.Left)
                && (!configManager.LookupOnMouseClickOnly || e.ChangedButton != configManager.LookupOnClickMouseButton)))
        {
            return;
        }

        if (configManager.LookupOnSelectOnly)
        {
            await FirstPopupWindow.LookupOnSelect(MainTextBox).ConfigureAwait(false);
        }

        else
        {
            await FirstPopupWindow.LookupOnMouseMoveOrClick(MainTextBox, true).ConfigureAwait(false);
        }
    }

    private void Window_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        _lookupDelayTimer.IsEnabled = false;
        _tsukikageLookupDelayTimer.IsEnabled = false;

        if (e.ChangedButton == ConfigManager.Instance.MiningModeMouseButton && FirstPopupWindow is { Opacity: not 0, MiningMode: false })
        {
            e.Handled = true;
            FirstPopupWindow.ShowMiningModeResults();
        }
        else if (e.ChangedButton is not MouseButton.Right)
        {
            if (FirstPopupWindow.Opacity is not 0)
            {
                PopupWindowUtils.HidePopups(0);
            }
        }
    }

    private void AdjustWindowsSize(Screen previousActiveScreen, DpiScale previousDpi)
    {
        double oldDpiAwareScreenWidth = previousActiveScreen.Bounds.Width / previousDpi.DpiScaleX;
        double oldDpiAwareScreenHeight = previousActiveScreen.Bounds.Height / previousDpi.DpiScaleY;

        DpiScale dpi = WindowsUtils.Dpi;
        Rectangle bounds = WindowsUtils.ActiveScreen.Bounds;
        double newDpiAwareScreenWidth = bounds.Width / dpi.DpiScaleX;
        double newDpiAwareScreenHeight = bounds.Height / dpi.DpiScaleY;

        double ratioX = oldDpiAwareScreenWidth / newDpiAwareScreenWidth;
        double ratioY = oldDpiAwareScreenHeight / newDpiAwareScreenHeight;

        if (ratioX is 1 && ratioY is 1)
        {
            return;
        }

        ConfigManager configManager = ConfigManager.Instance;
        configManager.MainWindowMaxDynamicHeight = Math.Round(configManager.MainWindowMaxDynamicHeight / ratioY);
        configManager.MainWindowMaxDynamicWidth = Math.Round(configManager.MainWindowMaxDynamicWidth / ratioX);
        if (SizeToContent is not SizeToContent.Manual)
        {
            if (configManager.MainWindowDynamicHeight)
            {
                MaxHeight = configManager.MainWindowMaxDynamicHeight;
            }
            if (configManager.MainWindowDynamicWidth)
            {
                MaxWidth = configManager.MainWindowMaxDynamicWidth;
            }
        }

        Width = Math.Round(Math.Min(WidthBeforeResolutionChange / ratioX, newDpiAwareScreenWidth));
        WidthBeforeResolutionChange = Width;

        Height = Math.Round(Math.Min(HeightBeforeResolutionChange / ratioY, newDpiAwareScreenHeight));
        HeightBeforeResolutionChange = Height;

        double newLeft = Math.Round(LeftPositionBeforeResolutionChange * previousDpi.DpiScaleX / ratioX);
        if (bounds.X > newLeft)
        {
            newLeft = bounds.X;
        }
        else if (newLeft > bounds.Right)
        {
            newLeft = bounds.Right - (Width * dpi.DpiScaleX);
        }

        double newTop = Math.Round(TopPositionBeforeResolutionChange * previousDpi.DpiScaleY / ratioY);
        if (bounds.Y > newTop)
        {
            newTop = bounds.Y;
        }
        else if (newTop > bounds.Bottom)
        {
            newTop = bounds.Bottom - (Height * dpi.DpiScaleY);
        }

        WinApi.MoveWindowToPosition(WindowHandle, newLeft, newTop);

        configManager.PopupMaxHeight = Math.Round(Math.Min(configManager.PopupMaxHeight / ratioY, newDpiAwareScreenHeight));
        configManager.PopupMaxWidth = Math.Round(Math.Min(configManager.PopupMaxWidth / ratioX, newDpiAwareScreenWidth));

        configManager.PopupYOffset = Math.Round(configManager.PopupYOffset / ratioY);
        configManager.PopupXOffset = Math.Round(configManager.PopupXOffset / ratioX);
        WindowsUtils.DpiAwareXOffset = configManager.PopupXOffset * dpi.DpiScaleX;
        WindowsUtils.DpiAwareYOffset = configManager.PopupYOffset * dpi.DpiScaleY;

        configManager.PopupYOffsetForVerticalText = Math.Round(configManager.PopupYOffsetForVerticalText / ratioY);
        configManager.PopupXOffsetForVerticalText = Math.Round(configManager.PopupXOffsetForVerticalText / ratioX);
        WindowsUtils.DpiAwareXOffsetForVerticalText = configManager.PopupXOffsetForVerticalText * dpi.DpiScaleX;
        WindowsUtils.DpiAwareYOffsetForVerticalText = configManager.PopupYOffsetForVerticalText * dpi.DpiScaleY;

        configManager.FixedPopupYPosition = Math.Round(configManager.FixedPopupYPosition / ratioY);
        if (bounds.Y > configManager.FixedPopupYPosition)
        {
            configManager.FixedPopupYPosition = bounds.Y;
        }
        else if (configManager.FixedPopupYPosition > bounds.Bottom)
        {
            configManager.FixedPopupYPosition = bounds.Bottom - (configManager.PopupMaxHeight * dpi.DpiScaleY);
        }

        configManager.FixedPopupXPosition = Math.Round(configManager.FixedPopupXPosition / ratioX);
        if (bounds.X > configManager.FixedPopupXPosition)
        {
            configManager.FixedPopupXPosition = bounds.X;
        }
        else if (configManager.FixedPopupXPosition > bounds.Right)
        {
            configManager.FixedPopupXPosition = bounds.Right - (configManager.PopupMaxWidth * dpi.DpiScaleX);
        }

        PopupWindow? currentPopupWindow = FirstPopupWindow;
        while (currentPopupWindow is not null)
        {
            currentPopupWindow.SetSizeToContent(configManager.PopupDynamicWidth, configManager.PopupDynamicHeight, configManager.PopupMaxWidth, configManager.PopupMaxHeight, configManager.PopupMinWidth, configManager.PopupMinHeight);
            currentPopupWindow = PopupWindowUtils.PopupWindows[currentPopupWindow.PopupIndex + 1];
        }

        if (configManager.AutoAdjustFontSizesOnResolutionChange)
        {
            double fontScale = ratioX * ratioY > 1
                ? Math.Min(ratioX, ratioY) * 0.75
                : Math.Max(ratioX, ratioY) / 0.75;

            FontSizeSlider.Value = Math.Round(FontSizeSlider.Value / fontScale);

            configManager.AlternativeSpellingsFontSize = Math.Round(configManager.AlternativeSpellingsFontSize / fontScale);
            configManager.DeconjugationInfoFontSize = Math.Round(configManager.DeconjugationInfoFontSize / fontScale);
            configManager.DefinitionsFontSize = Math.Round(configManager.DefinitionsFontSize / fontScale);
            configManager.DictTypeFontSize = Math.Round(configManager.DictTypeFontSize / fontScale);
            configManager.FrequencyFontSize = Math.Round(configManager.FrequencyFontSize / fontScale);
            configManager.PrimarySpellingFontSize = Math.Round(configManager.PrimarySpellingFontSize / fontScale);
            configManager.ReadingsFontSize = Math.Round(configManager.ReadingsFontSize / fontScale);
            configManager.AudioButtonFontSize = Math.Round(configManager.AudioButtonFontSize / fontScale);
            configManager.MiningButtonFontSize = Math.Round(configManager.MiningButtonFontSize / fontScale);
        }
    }

    private async void DisplaySettingsChanged(object? sender, EventArgs e)
    {
        await Dispatcher.BeginInvoke(HandleDisplaySettingsChange, DispatcherPriority.Background).Task.ConfigureAwait(false);
    }

    private void HandleDisplaySettingsChange()
    {
        ConfigManager configManager = ConfigManager.Instance;
        Screen previousActiveScreen = WindowsUtils.ActiveScreen;

        WindowsUtils.ActiveScreen = Screen.FromHandle(WindowHandle);
        DpiScale dpi = VisualTreeHelper.GetDpi(this);
        WindowsUtils.Dpi = dpi;
        WindowsUtils.DpiAwareXOffset = configManager.PopupXOffset * dpi.DpiScaleX;
        WindowsUtils.DpiAwareYOffset = configManager.PopupYOffset * dpi.DpiScaleY;
        WindowsUtils.DpiAwareXOffsetForVerticalText = configManager.PopupXOffsetForVerticalText * dpi.DpiScaleX;
        WindowsUtils.DpiAwareYOffsetForVerticalText = configManager.PopupYOffsetForVerticalText * dpi.DpiScaleY;

        Rectangle previousScreenBonds = previousActiveScreen.Bounds;
        Rectangle currentScreenBounds = WindowsUtils.ActiveScreen.Bounds;
        if (Math.Abs(previousScreenBonds.Width - currentScreenBounds.Width) <= 1 && Math.Abs(previousScreenBonds.Height - currentScreenBounds.Height) <= 1)
        {
            return;
        }

        DpiScale previousDpi = s_previousDpi ?? dpi;
        s_previousDpi = null;

        AdjustWindowsSize(previousActiveScreen, previousDpi);
    }

    private void Window_DpiChanged(object sender, DpiChangedEventArgs e)
    {
        ConfigManager configManager = ConfigManager.Instance;
        WindowsUtils.Dpi = e.NewDpi;
        WindowsUtils.DpiAwareXOffset = configManager.PopupXOffset * e.NewDpi.DpiScaleX;
        WindowsUtils.DpiAwareYOffset = configManager.PopupYOffset * e.NewDpi.DpiScaleY;
        WindowsUtils.DpiAwareXOffsetForVerticalText = configManager.PopupXOffsetForVerticalText * e.NewDpi.DpiScaleX;
        WindowsUtils.DpiAwareYOffsetForVerticalText = configManager.PopupYOffsetForVerticalText * e.NewDpi.DpiScaleY;
        s_previousDpi = e.OldDpi;
    }

    private void Window_LocationChanged(object sender, EventArgs e)
    {
        Screen currentScreen = Screen.FromHandle(WindowHandle);
        if (WindowsUtils.ActiveScreen.DeviceName == currentScreen.DeviceName)
        {
            return;
        }

        ConfigManager configManager = ConfigManager.Instance;
        WindowsUtils.ActiveScreen = currentScreen;
        DpiScale dpi = VisualTreeHelper.GetDpi(this);
        WindowsUtils.Dpi = dpi;
        WindowsUtils.DpiAwareXOffset = configManager.PopupXOffset * dpi.DpiScaleX;
        WindowsUtils.DpiAwareYOffset = configManager.PopupYOffset * dpi.DpiScaleY;
        WindowsUtils.DpiAwareXOffsetForVerticalText = configManager.PopupXOffsetForVerticalText * dpi.DpiScaleX;
        WindowsUtils.DpiAwareYOffsetForVerticalText = configManager.PopupYOffsetForVerticalText * dpi.DpiScaleY;
    }

    private void Border_OnMouseEnter(object sender, MouseEventArgs e)
    {
        if (FirstPopupWindow is { Opacity: not 0, MiningMode: false })
        {
            FirstPopupWindow.HidePopup();
        }

        ConfigManager configManager = ConfigManager.Instance;
        UpdateTextVisibility(true);

        if (configManager.ChangeMainWindowBackgroundOpacityOnUnhover)
        {
            Background.Opacity = OpacitySlider.Value / 100;
        }

        // For some reason, when DragMove() is used Mouse.GetPosition() returns Point(0, 0)/default(Point)
        if (e.GetPosition(this) == default)
        {
            return;
        }

        Border border = (Border)sender;
        if (LeftBorder == border || RightBorder == border)
        {
            Mouse.OverrideCursor = Cursors.SizeWE;
        }
        else if (TopBorder == border || BottomBorder == border)
        {
            Mouse.OverrideCursor = Cursors.SizeNS;
        }
        else if (TopRightBorder == border || BottomLeftBorder == border)
        {
            Mouse.OverrideCursor = Cursors.SizeNESW;
        }
        else if (BottomRightBorder == border || TopLeftBorder == border)
        {
            Mouse.OverrideCursor = Cursors.SizeNWSE;
        }
    }

    private void Border_OnMouseLeave(object sender, MouseEventArgs e)
    {
        if (Mouse.LeftButton is MouseButtonState.Released)
        {
            Mouse.OverrideCursor = Cursors.Arrow;
        }
    }

    private void ResizeWindow(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton is MouseButton.Left)
        {
            Border border = (Border)sender;
            nint wParam;
            if (LeftBorder == border)
            {
                wParam = 61441;
            }
            else if (RightBorder == border)
            {
                wParam = 61442;
            }
            else if (TopBorder == border)
            {
                wParam = 61443;
            }
            else if (TopLeftBorder == border)
            {
                wParam = 61444;
            }
            else if (TopRightBorder == border)
            {
                wParam = 61445;
            }
            else if (BottomBorder == border)
            {
                wParam = 61446;
            }
            else if (BottomLeftBorder == border)
            {
                wParam = 61447;
            }
            else // if (BottomRightBorder == border)
            {
                wParam = 61448;
            }

            if (SizeToContent is not SizeToContent.Manual)
            {
                MaxWidth = double.PositiveInfinity;
                MaxHeight = double.PositiveInfinity;
                MinWidth = 125;
                MinHeight = 50;
            }

            WinApi.ResizeWindow(WindowHandle, wParam);

            LeftPositionBeforeResolutionChange = Left;
            TopPositionBeforeResolutionChange = Top;
            WidthBeforeResolutionChange = ActualWidth;
            HeightBeforeResolutionChange = ActualHeight;

            MagpieUtils.UpdateDeadZoneCheckingState();
        }
        else if (e.ChangedButton is MouseButton.Right)
        {
            if (FirstPopupWindow.Opacity is not 0)
            {
                PopupWindowUtils.HidePopups(0);
            }
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton is MouseButtonState.Pressed)
        {
            DragMove();
        }

        ConfigManager configManager = ConfigManager.Instance;
        if (e.ClickCount is 2)
        {
            DpiScale dpi = WindowsUtils.Dpi;
            bool useMagpiePositioning = MagpieUtils.UseMagpiePositioning();
            Rect referenceWindowRect = !useMagpiePositioning
                ? WindowsUtils.ActiveScreen.WorkingArea.ToRect()
                : MagpieUtils.MagpieWindowRect;

            double topPosition;
            if (configManager is { RepositionMainWindowOnTextChangeByBottomPosition: true, MainWindowDynamicHeight: true })
            {
                topPosition = GetDynamicYPosition(configManager.MainWindowFixedBottomPosition, useMagpiePositioning);
            }
            else if (configManager.PositionPopupAboveCursor)
            {
                topPosition = referenceWindowRect.Bottom - (Height * dpi.DpiScaleY);
                if (topPosition < referenceWindowRect.Top)
                {
                    topPosition = referenceWindowRect.Top;
                }
            }
            else
            {
                topPosition = referenceWindowRect.Top;
            }

            double leftPosition = configManager is { RepositionMainWindowOnTextChangeByRightPosition: true, MainWindowDynamicWidth: true }
                ? GetDynamicXPosition(configManager.MainWindowFixedRightPosition)
                : referenceWindowRect.Left;

            WinApi.MoveWindowToPosition(WindowHandle, leftPosition, topPosition);

            double dpiAwareWidth = referenceWindowRect.Width / dpi.DpiScaleX;
            double width = !configManager.MainWindowDynamicWidth || Width > dpiAwareWidth
                ? dpiAwareWidth
                : Width;

            if (configManager.MainWindowMaxDynamicWidth < width)
            {
                configManager.MainWindowMaxDynamicWidth = width;
                MaxWidth = width;
            }

            Width = width;
            WidthBeforeResolutionChange = width;
        }

        LeftPositionBeforeResolutionChange = Left;
        TopPositionBeforeResolutionChange = Top;
        MagpieUtils.UpdateDeadZoneCheckingState();
    }

    private void MainTextBox_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        _lookupDelayTimer.IsEnabled = false;
        _tsukikageLookupDelayTimer.IsEnabled = false;

        ManageDictionariesMenuItem.IsEnabled = DictUtils.DictsReady && DictUtils.Dicts.Values.All(static dict => !dict.Updating);
        ManageFrequenciesMenuItem.IsEnabled = FreqUtils.FreqsReady && FreqUtils.FreqDicts.Values.All(static freq => !freq.Updating);

        bool textSelected = !string.IsNullOrWhiteSpace(MainTextBox.SelectedText);
        SearchMenuItem.IsEnabled = textSelected;
        AnkiSearchMenuItem.IsEnabled = textSelected;

        bool customNameDictReady = DictUtils.SingleDictTypeDicts.TryGetValue(DictType.CustomNameDictionary, out Dict? customNameDict) && customNameDict.Ready;
        bool profileCustomNameDictReady = DictUtils.SingleDictTypeDicts.TryGetValue(DictType.ProfileCustomNameDictionary, out Dict? profileCustomNameDict) && profileCustomNameDict.Ready;
        AddNameMenuItem.IsEnabled = customNameDictReady && profileCustomNameDictReady;

        bool customWordDictReady = DictUtils.SingleDictTypeDicts.TryGetValue(DictType.CustomWordDictionary, out Dict? customWordDict) && customWordDict.Ready;
        bool profileCustomWordDictReady = DictUtils.SingleDictTypeDicts.TryGetValue(DictType.ProfileCustomWordDictionary, out Dict? profileCustomWordDict) && profileCustomWordDict.Ready;
        AddWordMenuItem.IsEnabled = customWordDictReady && profileCustomWordDictReady;

        EnableEditingMenuItem.IsChecked = !MainTextBox.IsReadOnly;

        int charIndex = MainTextBox.GetCharacterIndexFromPoint(Mouse.GetPosition(MainTextBox), false);
        ContextMenuIsOpening = charIndex >= MainTextBox.SelectionStart && charIndex <= MainTextBox.SelectionStart + MainTextBox.SelectionLength;

        // Capture the match before hiding the popup or receiving new text from the clipboard.
        if (ConfigManager.Instance.LLMIntegration)
        {
            PrepareUsageExplanation(charIndex, textSelected && ContextMenuIsOpening);
        }

        if (FirstPopupWindow.Opacity is not 0)
        {
            PopupWindowUtils.HidePopups(0);
        }

        if (!ContextMenuIsOpening && MainTextBox.SelectionLength > 0)
        {
            WindowsUtils.Unselect(MainTextBox);
        }

        ContextMenuIsOpening = false;
        _contextMenuIsClosed = false;
    }

    public bool IsMouseWithinWindowBounds()
    {
        Interop.Point mousePosition = WinApi.GetMousePosition();
        DpiScale dpi = WindowsUtils.Dpi;
        double physicalWidth = ActualWidth * dpi.DpiScaleX;
        double physicalHeight = ActualHeight * dpi.DpiScaleY;
        double physicalLeft = Left * dpi.DpiScaleX;
        double physicalTop = Top * dpi.DpiScaleY;
        return mousePosition.X > physicalLeft && mousePosition.X - physicalWidth < physicalLeft
            && mousePosition.Y > physicalTop && mousePosition.Y - physicalHeight < physicalTop;
    }

    public void UpdateFocusBorder()
    {
        // A hover lookup can give WPF local focus while another app receives keystrokes.
        FocusBorder.Visibility = ConfigManager.Instance.ShowMainWindowBorderOnFocus
            && Keyboard.FocusedElement is not null && WinApi.IsJLForeground()
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    public void UpdateTextVisibility(bool showText)
    {
        ConfigManager configManager = ConfigManager.Instance;
        bool hideText = !showText && configManager.TextOnlyVisibleOnHover;
        MainGrid.Opacity = hideText ? 0d : 1d;

        if (!showText && !hideText && configManager.BlurTextOnUnhover)
        {
            if (MainTextBoxEffectWrapper.Effect is not BlurEffect)
            {
                MainTextBoxEffectWrapper.Effect = _blurEffect;
            }
        }
        else
        {
            MainTextBoxEffectWrapper.Effect = null;
        }
    }

    public void ChangeVisibility()
    {
        ConfigManager configManager = ConfigManager.Instance;
        if (WindowState is WindowState.Minimized
            || FirstPopupWindow.Opacity is not 0
            || Mouse.LeftButton is MouseButtonState.Pressed
            || IsMouseWithinWindowBounds()
            || ManageDictionariesWindow.IsItVisible()
            || ManageFrequenciesWindow.IsItVisible()
            || ManageAudioSourcesWindow.IsItVisible()
            || AddNameWindow.IsItVisible()
            || AddWordWindow.IsItVisible()
            || PreferencesWindow.IsItVisible()
            || StatsWindow.IsItVisible()
            || MainTextBoxContextMenu.IsVisible
            || TitleBarContextMenu.IsVisible
            || (!configManager.TextBoxIsReadOnly && _input?.ImeState is InputMethodState.On))
        {
            return;
        }

        if (!_passThroughMode)
        {
            UpdateTextVisibility(false);

            if (configManager.ChangeMainWindowBackgroundOpacityOnUnhover)
            {
                Background.Opacity = configManager.MainWindowBackgroundOpacityOnUnhover / 100;
            }

            if (configManager is { RestoreFocusToPreviouslyActiveWindow: true, Focusable: true }
                && (configManager.MainWindowFocusOnHover || configManager.PopupFocusOnLookup))
            {
                nint lastActiveWindowHandle = WindowsUtils.LastActiveWindowHandle;
                if (lastActiveWindowHandle is not 0 && lastActiveWindowHandle != WindowHandle)
                {
                    WinApi.GiveFocusToWindow(lastActiveWindowHandle);
                }
            }
        }

        if (configManager.AutoPauseOrResumeMpvOnHoverChange)
        {
            MpvUtils.ResumePlayback().SafeFireAndForget("Unexpected error while resuming playback");
        }
    }

    private void Window_MouseLeave(object sender, MouseEventArgs e)
    {
        ConfigManager configManager = ConfigManager.Instance;
        if (IsMouseOver
            || FirstPopupWindow.MiningMode
            || (FirstPopupWindow.IsMouseOver
                && (configManager.FixedPopupPositioning
                    || FirstPopupWindow.UnavoidableMouseEnter)))
        {
            return;
        }

        if (configManager.AutoPauseOrResumeMpvOnHoverChange)
        {
            MouseEnterDueToFirstPopupHide = IsMouseWithinWindowBounds();
        }

        FirstPopupWindow.HidePopup();
        ChangeVisibility();
    }

    // ReSharper disable once AsyncVoidMethod
    private async void Window_MouseEnter(object sender, MouseEventArgs e)
    {
        ConfigManager configManager = ConfigManager.Instance;
        UpdateTextVisibility(true);

        if (configManager.ChangeMainWindowBackgroundOpacityOnUnhover)
        {
            Background.Opacity = OpacitySlider.Value / 100;
        }

        if (configManager is { Focusable: true, MainWindowFocusOnHover: true })
        {
            if (configManager.RestoreFocusToPreviouslyActiveWindow)
            {
                nint lastActiveWindowHandle = WinApi.GetActiveWindowHandle();
                if (lastActiveWindowHandle != WindowHandle)
                {
                    WindowsUtils.LastActiveWindowHandle = lastActiveWindowHandle;
                }
            }

            WinApi.StealFocus(WindowHandle);
            _ = Focus();
        }

        if (configManager.AutoPauseOrResumeMpvOnHoverChange)
        {
            if (_contextMenuIsClosed)
            {
                await MpvUtils.PausePlayback(MouseEnterDueToFirstPopupHide).ConfigureAwait(false);
            }
        }

        MouseEnterDueToFirstPopupHide = false;
    }

    private async void Window_StateChanged(object sender, EventArgs e)
    {
        ConfigManager configManager = ConfigManager.Instance;
        CoreConfigManager coreConfigManager = CoreConfigManager.Instance;
        if (WindowState is WindowState.Minimized)
        {
            if (configManager.StopIncreasingTimeAndCharStatsWhenMinimized)
            {
                StatsUtils.StopTimeStatStopWatch();
            }

            if (configManager.GlobalHotKeys)
            {
                OrderedDictionary<string, KeyGesture> globalKeyGestureNameToKeyGestureDict = KeyGestureUtils.GlobalKeyGestureNameToKeyGestureDict;

                string[] namesOfKeyGesturesThatCanBeUsedWhileJLIsMinimized = KeyGestureUtils.NamesOfKeyGesturesThatCanBeUsedWhileJLIsMinimized;
                List<int> keyGestureIdsToIgnore = new(namesOfKeyGesturesThatCanBeUsedWhileJLIsMinimized.Length);
                foreach (string name in namesOfKeyGesturesThatCanBeUsedWhileJLIsMinimized)
                {
                    int id = globalKeyGestureNameToKeyGestureDict.IndexOf(name);
                    if (id >= 0)
                    {
                        keyGestureIdsToIgnore.Add(id);
                    }
                }

                if (keyGestureIdsToIgnore.Count > 0)
                {
                    WinApi.UnregisterAllGlobalHotKeys(WindowHandle, keyGestureIdsToIgnore.AsReadOnlySpan());
                }
                else
                {
                    WinApi.UnregisterAllGlobalHotKeys(WindowHandle);
                }
            }

            await Dispatcher.BeginInvoke(() =>
            {
                if (WindowState is WindowState.Minimized)
                {
                    FirstPopupWindow.Owner = null;
                    FirstPopupWindow.Hide();
                    FirstPopupWindow.Show();
                }
            }, DispatcherPriority.Background).Task.ConfigureAwait(false);
        }

        else
        {
            if (configManager.StopIncreasingTimeAndCharStatsWhenMinimized
                && (coreConfigManager.CaptureTextFromClipboard || coreConfigManager.CaptureTextFromWebSocket || coreConfigManager.CaptureTextFromTsukikageWebsocket))
            {
                StatsUtils.StartTimeStatStopWatch();
            }

            if (configManager.GlobalHotKeys)
            {
                WinApi.RegisterAllGlobalHotKeys(WindowHandle);
            }

            if (SizeToContent is SizeToContent.Manual && (configManager.MainWindowDynamicHeight || configManager.MainWindowDynamicWidth))
            {
                SetSizeToContent(configManager.MainWindowDynamicWidth, configManager.MainWindowDynamicHeight, configManager.MainWindowMaxDynamicWidth, configManager.MainWindowMaxDynamicHeight, configManager.MainWindowMinDynamicWidth, configManager.MainWindowMinDynamicHeight, configManager.MainWindowWidth, configManager.MainWindowHeight);
            }

            ChangeVisibility();

            UpdatePosition();
            if (configManager.AlwaysOnTop)
            {
                WinApi.BringToFront(WindowHandle);
            }

            await Dispatcher.BeginInvoke(() =>
            {
                if (WindowState is not WindowState.Minimized)
                {
                    FirstPopupWindow.Owner = this;
                    FirstPopupWindow.Hide();
                    FirstPopupWindow.Show();
                }
            }, DispatcherPriority.Background).Task.ConfigureAwait(false);
        }
    }

    private void TitleBar_MouseEnter(object sender, MouseEventArgs e)
    {
        if (FirstPopupWindow is { Opacity: not 0, MiningMode: false })
        {
            FirstPopupWindow.HidePopup();
        }

        if (ConfigManager.Instance.HideAllTitleBarButtonsWhenMouseIsNotOverTitleBar)
        {
            ShowTitleBarButtons();
        }
    }

    private void TitleBar_MouseLeave(object sender, MouseEventArgs e)
    {
        if (!ConfigManager.Instance.HideAllTitleBarButtonsWhenMouseIsNotOverTitleBar
            || FontSizeButton.IsMouseOver
            || OpacityButton.IsMouseOver
            || MinimizeButton.IsMouseOver
            || CloseButton.IsMouseOver
            || FontSizeSlider.IsVisible
            || OpacitySlider.IsVisible)
        {
            return;
        }

        HideTitleBarButtons();
    }

    private void TitleBarButtonMouseLeave(object sender, MouseEventArgs e)
    {
        ConfigManager configManager = ConfigManager.Instance;
        if (!configManager.HideAllTitleBarButtonsWhenMouseIsNotOverTitleBar
            || FontSizeSlider.IsVisible
            || OpacitySlider.IsVisible)
        {
            return;
        }

        HideTitleBarButtons();
    }

    private void Swipe(Point currentPosition)
    {
        //Swipe down
        if (MainTextBox.VerticalOffset is 0
            && currentPosition.Y > _swipeStartPoint.Y + 50)
        {
            BacklogUtils.ShowPreviousBacklogItem();
        }

        //Swipe up
        else if (MainTextBox.GetLastVisibleLineIndex() == MainTextBox.LineCount - 1
                 && currentPosition.Y < _swipeStartPoint.Y - 50)
        {
            BacklogUtils.ShowNextBacklogItem();
        }
    }

    private void MainTextBox_PreviewTouchDown(object sender, TouchEventArgs e)
    {
        _swipeStartPoint = e.GetTouchPoint(this).Position;
    }

    private void MainTextBox_PreviewTouchUp(object sender, TouchEventArgs e)
    {
        if (MainTextBox.SelectionLength is 0)
        {
            Swipe(e.GetTouchPoint(this).Position);
        }
    }

    private void TitleBar_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        _lookupDelayTimer.IsEnabled = false;
        _tsukikageLookupDelayTimer.IsEnabled = false;

        if (FirstPopupWindow.Opacity is not 0)
        {
            PopupWindowUtils.HidePopups(0);
        }
        _contextMenuIsClosed = false;
    }

    public void UpdatePosition()
    {
        ConfigManager configManager = ConfigManager.Instance;
        if (configManager is { RepositionMainWindowOnTextChangeByBottomPosition: true, MainWindowDynamicHeight: true }
            or { RepositionMainWindowOnTextChangeByRightPosition: true, MainWindowDynamicWidth: true })
        {
            Opacity = 0d;
            UpdateLayout();
            Opacity = 1d;

            DpiScale dpi = WindowsUtils.Dpi;
            double currentTop = Top * dpi.DpiScaleY;
            double newTop = currentTop;
            if (configManager is { RepositionMainWindowOnTextChangeByBottomPosition: true, MainWindowDynamicHeight: true })
            {
                newTop = GetDynamicYPosition(configManager.MainWindowFixedBottomPosition, MagpieUtils.UseMagpiePositioning());
            }

            double currentLeft = Left * dpi.DpiScaleX;
            double newLeft = currentLeft;
            if (configManager is { RepositionMainWindowOnTextChangeByRightPosition: true, MainWindowDynamicWidth: true })
            {
                newLeft = GetDynamicXPosition(configManager.MainWindowFixedRightPosition);
            }

            if (Math.Abs(currentLeft - newLeft) >= 1 || Math.Abs(currentTop - newTop) >= 1)
            {
                WinApi.MoveWindowToPosition(WindowHandle, newLeft, newTop);

                LeftPositionBeforeResolutionChange = Left;
                TopPositionBeforeResolutionChange = Top;
            }
        }

        HeightBeforeResolutionChange = Height;
        WidthBeforeResolutionChange = Width;
        MagpieUtils.UpdateDeadZoneCheckingState();
    }

    private double GetDynamicXPosition(double rightPosition)
    {
        double currentWidth = ActualWidth * WindowsUtils.Dpi.DpiScaleX;
        Screen activeScreen = WindowsUtils.ActiveScreen;

        if (MagpieUtils.IsMagpieScaling())
        {
            Rect magpieWindowRect = MagpieUtils.MagpieWindowRect;
            if (rightPosition is 0)
            {
                rightPosition = (magpieWindowRect.Left + magpieWindowRect.Right - currentWidth) / 2;
            }
            else if (rightPosition is -1 or -2)
            {
                rightPosition = magpieWindowRect.Right - currentWidth;
            }
            else
            {
                return Math.Max(activeScreen.Bounds.Left, rightPosition);
            }

            return Math.Max(magpieWindowRect.Left, rightPosition);
        }

        if (rightPosition is 0)
        {
            rightPosition = (activeScreen.Bounds.Left + activeScreen.Bounds.Right - currentWidth) / 2;
        }
        else if (rightPosition is -1)
        {
            rightPosition = activeScreen.WorkingArea.Right - currentWidth;
        }
        else if (rightPosition is -2)
        {
            rightPosition = activeScreen.Bounds.Right - currentWidth;
        }

        return Math.Max(rightPosition is -1 ? activeScreen.WorkingArea.Left : activeScreen.Bounds.Left, rightPosition);
    }

    private double GetDynamicYPosition(double bottomPosition, bool useMagpiePositioning)
    {
        double currentHeight = ActualHeight * WindowsUtils.Dpi.DpiScaleY;
        Screen activeScreen = WindowsUtils.ActiveScreen;

        if (useMagpiePositioning)
        {
            Rect magpieWindowRect = MagpieUtils.MagpieWindowRect;
            if (bottomPosition is -2 or -1)
            {
                bottomPosition = magpieWindowRect.Bottom - currentHeight;
            }
            else if (bottomPosition is 0)
            {
                bottomPosition = (magpieWindowRect.Top + magpieWindowRect.Bottom - currentHeight) / 2;
            }
            else
            {
                return Math.Max(activeScreen.Bounds.Top, bottomPosition);
            }

            return Math.Max(magpieWindowRect.Top, bottomPosition);
        }

        if (bottomPosition is -2)
        {
            bottomPosition = activeScreen.Bounds.Bottom - currentHeight;
        }
        else if (bottomPosition is -1)
        {
            bottomPosition = activeScreen.WorkingArea.Bottom - currentHeight;
        }
        else if (bottomPosition is 0)
        {
            bottomPosition = (activeScreen.Bounds.Top + activeScreen.Bounds.Bottom - currentHeight) / 2;
        }

        return Math.Max(bottomPosition is -1 ? activeScreen.WorkingArea.Top : activeScreen.Bounds.Top, bottomPosition);
    }

    public void SetSizeToContent(bool dynamicWidth, bool dynamicHeight, double maxWidth, double maxHeight, double minWidth, double minHeight, double width, double height)
    {
        if (dynamicWidth && dynamicHeight)
        {
            MaxHeight = maxHeight;
            MaxWidth = maxWidth;
            MinHeight = minHeight;
            MinWidth = minWidth;
            SizeToContent = SizeToContent.WidthAndHeight;
        }

        else if (dynamicHeight)
        {
            MaxHeight = maxHeight;
            MinHeight = minHeight;
            MaxWidth = double.PositiveInfinity;
            MinWidth = 125;
            SizeToContent = SizeToContent.Height;
            Width = width;
        }

        else if (dynamicWidth)
        {
            MaxHeight = double.PositiveInfinity;
            MinHeight = 50;
            MaxWidth = maxWidth;
            MinWidth = minWidth;
            SizeToContent = SizeToContent.Width;
            Height = height;
        }

        else
        {
            SizeToContent = SizeToContent.Manual;
            MaxHeight = double.PositiveInfinity;
            MaxWidth = double.PositiveInfinity;
            MinHeight = 50;
            MinWidth = 125;
            Width = width;
            Height = height;
        }
    }

    // ReSharper disable once AsyncVoidMethod
    private async void Window_ContextMenuClosing(object sender, ContextMenuEventArgs e)
    {
        _contextMenuIsClosed = true;
        ConfigManager configManager = ConfigManager.Instance;
        if (WindowState is WindowState.Minimized
            || IsMouseOver
            || FirstPopupWindow.Opacity is not 0
            || ManageDictionariesWindow.IsItVisible()
            || ManageFrequenciesWindow.IsItVisible()
            || ManageAudioSourcesWindow.IsItVisible()
            || AddNameWindow.IsItVisible()
            || AddWordWindow.IsItVisible()
            || PreferencesWindow.IsItVisible()
            || StatsWindow.IsItVisible()
            || MainTextBoxContextMenu.IsVisible
            || TitleBarContextMenu.IsVisible
            || Mouse.LeftButton is MouseButtonState.Pressed
            || (!configManager.TextBoxIsReadOnly && _input?.ImeState is InputMethodState.On))
        {
            return;
        }

        if (!_passThroughMode)
        {
            UpdateTextVisibility(false);

            if (configManager.ChangeMainWindowBackgroundOpacityOnUnhover)
            {
                Background.Opacity = configManager.MainWindowBackgroundOpacityOnUnhover / 100;
            }

            if (configManager is { RestoreFocusToPreviouslyActiveWindow: true, Focusable: true }
                && (configManager.MainWindowFocusOnHover || configManager.PopupFocusOnLookup))
            {
                nint lastActiveWindowHandle = WindowsUtils.LastActiveWindowHandle;
                if (lastActiveWindowHandle is not 0 && lastActiveWindowHandle != WindowHandle)
                {
                    WinApi.GiveFocusToWindow(lastActiveWindowHandle);
                }
            }
        }

        if (configManager.AutoPauseOrResumeMpvOnHoverChange)
        {
            await MpvUtils.ResumePlayback().ConfigureAwait(false);
        }
    }

    private void MoveWindowToScreen()
    {
        Interop.Point mousePosition = WinApi.GetMousePosition();
        if (!WindowsUtils.ActiveScreen.Bounds.Contains(mousePosition.X, mousePosition.Y))
        {
            Rectangle workingArea = Screen.FromPoint(new System.Drawing.Point(mousePosition.X, mousePosition.Y)).WorkingArea;

            Opacity = 0d;
            UpdateLayout();

            bool isMinimized = WindowState is WindowState.Minimized;
            if (isMinimized)
            {

                if (ConfigManager.Instance.Focusable)
                {
                    WindowState = WindowState.Normal;
                }
                else
                {
                    // If another window is not set as active window
                    // Main Window gets activated on restore
                    WinApi.ActivateWindow(FirstPopupWindow.WindowHandle);
                    WinApi.RestoreWindow(WindowHandle);
                }
            }

            WinApi.MoveWindowToPosition(WindowHandle, workingArea.X, workingArea.Y);
            HandleDisplaySettingsChange();
            UpdatePosition();

            if (isMinimized)
            {
                if (ConfigManager.Instance.Focusable)
                {
                    WindowState = WindowState.Minimized;
                }
                else
                {
                    WinApi.MinimizeWindow(WindowHandle);
                }
            }

            Opacity = 1d;
        }
    }

    public void HandlePassThroughKeyGesture()
    {
        ConfigManager configManager = ConfigManager.Instance;
        if (!_passThroughMode)
        {
            if (configManager.GlobalHotKeys)
            {
                _passThroughMode = true;
                WinApi.SetTransparentStyle(WindowHandle);

                UpdateTextVisibility(true);
                FontSizeSlider.Visibility = Visibility.Collapsed;
                OpacitySlider.Visibility = Visibility.Collapsed;

                HideTitleBarButtons();

                if (configManager.Focusable)
                {
                    nint lastActiveWindowHandle = WindowsUtils.LastActiveWindowHandle;
                    if (configManager.RestoreFocusToPreviouslyActiveWindow
                        && (configManager.PopupFocusOnLookup || configManager.MainWindowFocusOnHover)
                        && lastActiveWindowHandle is not 0
                        && lastActiveWindowHandle != WindowHandle
                        && FirstPopupWindow.Opacity is 0)
                    {
                        WinApi.GiveFocusToWindow(lastActiveWindowHandle);
                    }
                    else
                    {
                        Keyboard.ClearFocus();
                    }
                }
            }
        }
        else
        {
            _passThroughMode = false;
            WinApi.UnsetTransparentStyle(WindowHandle);

            Background.Opacity = OpacitySlider.Value / 100;
            _ = MainTextBox.Focus();
            ChangeVisibility();
            ChangeVisibilityOfTitleBarButtons();
        }
    }

    private void ToggleIsReadOnly(object sender, RoutedEventArgs e)
    {
        HandleTextBoxReadOnlyToggle();
    }

    private void PopupAutoHideTimerEvent(object? sender, EventArgs e)
    {
        PopupAutoHideTimer.Stop();

        PopupWindow? hoveredPopup = null;
        PopupWindow? currentPopupWindow = PopupWindowUtils.PopupWindows[0];
        while (currentPopupWindow is not null)
        {
            if (currentPopupWindow.IsMouseOver)
            {
                hoveredPopup = currentPopupWindow;
                break;
            }

            currentPopupWindow = PopupWindowUtils.PopupWindows[currentPopupWindow.PopupIndex + 1];
        }

        bool hidPopup = false;
        if (hoveredPopup is null)
        {
            if (FirstPopupWindow.Opacity is not 0)
            {
                TextBox textBox = MainTextBox;
                PopupWindow? childPopup = PopupWindowUtils.PopupWindows[FirstPopupWindow.PopupIndex + 1];
                int charPosition = textBox.GetCharacterIndexFromPoint(Mouse.GetPosition(textBox), false);
                if (charPosition >= 0)
                {
                    charPosition = JapaneseUtils.GetLookupStartPosition(textBox.Text, charPosition);
                }

                if ((childPopup is not null && childPopup.Opacity is not 0)
                    || FirstPopupWindow.CurrentSourceTextCharPosition != charPosition)
                {
                    PopupWindowUtils.HidePopups(FirstPopupWindow.PopupIndex);
                    hidPopup = true;
                }
            }
        }

        else
        {
            PopupWindow? popupWindow = PopupWindowUtils.PopupWindows[hoveredPopup.PopupIndex + 1];
            if (popupWindow is not null)
            {
                if (popupWindow.Opacity is not 0)
                {
                    PopupWindow? childPopup = PopupWindowUtils.PopupWindows[popupWindow.PopupIndex + 1];
                    TextBox? textBox = popupWindow.PreviousTextBox;
                    int charPosition = textBox?.GetCharacterIndexFromPoint(Mouse.GetPosition(textBox), false) ?? -1;
                    if (charPosition >= 0)
                    {
                        Debug.Assert(textBox is not null);
                        charPosition = JapaneseUtils.GetLookupStartPosition(textBox.Text, charPosition);
                    }

                    if ((childPopup is not null && childPopup.Opacity is not 0)
                        || popupWindow.CurrentSourceTextCharPosition != charPosition)
                    {
                        PopupWindowUtils.HidePopups(popupWindow.PopupIndex);
                        hidPopup = true;
                    }
                }
            }
        }

        if (!hidPopup && !PopupAutoHideTimer.IsEnabled)
        {
            PopupAutoHideTimer.IsEnabled = true;
        }
    }

    public void SetPopupAutoHideTimer()
    {
        PopupAutoHideTimer.Interval = TimeSpan.FromMilliseconds(ConfigManager.Instance.AutoHidePopupIfMouseIsNotOverItDelayInMilliseconds);
        PopupAutoHideTimer.IsEnabled = true;
    }

    public void Dispose()
    {
        _lookupDelayTimer.Tick -= LookupDelayTimer_Elapsed;
        _tsukikageLookupDelayTimer.Tick -= TsukikageLookupDelayTimer_Elapsed;
        PopupAutoHideTimer.Tick -= PopupAutoHideTimerEvent;
        SystemEvents.DisplaySettingsChanged -= DisplaySettingsChanged;
    }

    private void MainTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _lastCharPosition = -1;
        _lookupDelayTimer.Stop();
        _tsukikageLookupDelayTimer.Stop();
    }
}
