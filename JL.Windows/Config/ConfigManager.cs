using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using HandyControl.Data;
using JL.Core.Config;
using JL.Core.External.LLM;
using JL.Core.Frontend;
using JL.Core.Network;
using JL.Core.Network.WebSocket;
using JL.Core.Statistics;
using JL.Core.Utilities;
using JL.Windows.Backlog;
using JL.Windows.GUI;
using JL.Windows.GUI.CustomControls;
using JL.Windows.GUI.Notification;
using JL.Windows.GUI.Popup;
using JL.Windows.Interop;
using JL.Windows.Utilities;
using Microsoft.Data.Sqlite;
using Rectangle = System.Drawing.Rectangle;

namespace JL.Windows.Config;

internal sealed class ConfigManager
{
    public static ConfigManager Instance { get; private set; } = new();

    private const string TopLeft = nameof(TopLeft);
    private const string TopRight = nameof(TopRight);
    private const string BottomLeft = nameof(BottomLeft);
    private const string BottomRight = nameof(BottomRight);

    #region General

    public bool LLMIntegration { get; private set; }
    public string LLMAddress { get; private set; } = LLMClient.DefaultUrl;
    public string LLMModel { get; private set; } = LLMClient.DefaultModel;
    public LLMThinkingLevel LLMDefaultThinkingLevel { get; private set; } = LLMClient.DefaultThinkingLevel;
    public string LLMApiKey { get; private set; } = "";
    public string LLMExplainPrompt { get; private set; } = LLMPrompt.DefaultTemplate;

    public bool InactiveLookupMode { get; set; } // = false;
    public Brush HighlightColor { get; private set; } = Brushes.AliceBlue;
    public bool RequireLookupKeyPress { get; private set; } // = false;
    public bool LookupOnSelectOnly { get; private set; } // = false;
    public bool LookupOnMouseClickOnly { get; private set; } // = false;
    public KeyGesture LookupKeyKeyGesture { get; private set; } = new(Key.LeftShift, ModifierKeys.None);
    public bool EnableMiningModeForDelayedLookups { get; private set; } // = false;
    public bool HighlightLongestMatch { get; private set; } // = false;
    public bool AutoPlayAudio { get; private set; } // = false;
    public bool Focusable { get; private set; } = true;
    public bool RestoreFocusToPreviouslyActiveWindow { get; private set; } // = false;
    public MouseButton MiningModeMouseButton { get; private set; } = MouseButton.Middle;
    public MouseButton LookupOnClickMouseButton { get; private set; } = MouseButton.Left;

    #endregion

    #region MainWindow

    public double MainWindowWidth { get; set; } = 800;
    public double MainWindowHeight { get; set; } = 200;
    public bool MainWindowDynamicHeight { get; private set; } = true;
    public bool MainWindowDynamicWidth { get; private set; } // = false;
    public Brush MainWindowTextColor { get; private set; } = Brushes.White;
    public Brush MainWindowBacklogTextColor { get; private set; } = Brushes.Bisque;
    public bool AlwaysOnTop { get; set; } = true;
    public bool TextOnlyVisibleOnHover { get; set; } // = false;
    public bool BlurTextOnUnhover { get; private set; } // = false;
    public bool ChangeMainWindowBackgroundOpacityOnUnhover { get; private set; } // = false;
    public double MainWindowBackgroundOpacityOnUnhover { get; private set; } = 0.2; // 0.2-100
    public bool AutoPauseOrResumeMpvOnHoverChange { get; private set; } // = false;
    public bool TextBoxIsReadOnly { get; set; } = true;
    public bool OnlyCaptureTextWithJapaneseChars { get; private set; } = true;
    public bool DisableLookupsForNonJapaneseCharsInMainWindow { get; private set; } // = false;
    public bool MainWindowFocusOnHover { get; private set; } // = false;
    public bool ShowMainWindowBorderOnFocus { get; private set; } // = false;
    public bool SteppedBacklogWithMouseWheel { get; private set; } = true;
    public bool HideAllTitleBarButtonsWhenMouseIsNotOverTitleBar { get; set; } = true;
    public int MaxBacklogCapacity { get; private set; } = -1;
    public bool AlwaysShowBacklog { get; private set; } // = false;
    public bool AutoSaveBacklogBeforeClosing { get; private set; } // = false;
    public bool SaveBacklogTimestamps { get; private set; } // = false;
    public bool AutoSaveSessionStatsBeforeClosing { get; private set; } // = false;
    public bool TextToSpeechOnTextChange { get; private set; } // = false;
    public bool HidePopupsOnTextChange { get; private set; } = true;
    public bool AlwaysShowMainTextBoxCaret { get; set; } // = false;
    public double MainWindowMaxDynamicWidth { get; set; } = 800;
    public double MainWindowMaxDynamicHeight { get; set; } = 269;
    public double MainWindowMinDynamicWidth { get; set; } = 125;
    public double MainWindowMinDynamicHeight { get; set; } = 50;
    private EffectMode MainTextBoxEffect { get; set; } = EffectMode.DropShadow;
    private bool HorizontallyCenterMainWindowText { get; set; } // = false;
    public bool DiscardIdenticalText { get; set; } // = false;
    public bool DiscardIdenticalTextAllBacklog { get; set; } // = false;
    public bool MergeSequentialTextsWhenTheyMatch { get; private set; } // = false;
    public bool AllowPartialMatchingForTextMerge { get; private set; } // = false;
    public double MaxDelayBetweenCopiesForMergingMatchingSequentialTextsInMilliseconds { get; private set; } = 5000;
    public int MaxTextLengthToCapture { get; private set; } // = 0;
    public bool TextBoxUseCustomLineHeight { get; private set; } // = false;
    public double TextBoxCustomLineHeight { get; private set; } = 75;
    public bool RepositionMainWindowOnTextChangeByBottomPosition { get; private set; } // = false;
    public double MainWindowFixedBottomPosition { get; private set; } = -2;
    public bool RepositionMainWindowOnTextChangeByRightPosition { get; private set; } // = false;
    public double MainWindowFixedRightPosition { get; private set; } // = 0;
    public Color MainTextBoxDropShadowEffectColor { get; private set; } = Colors.Black;
    public double MainTextBoxDropShadowEffectShadowDepth { get; private set; } = 2;
    public double MainTextBoxDropShadowEffectBlurRadius { get; private set; } = 8;
    public int MainTextBoxDropShadowEffectBlurOpacity { get; private set; } = 100;
    public int MainTextBoxDropShadowEffectDirection { get; private set; } = 315;
    public int MainWindowLookupDelay { get; private set; } // 0
    private VerticalAlignment MainWindowTextVerticalAlignment { get; set; } = VerticalAlignment.Top;

    #endregion

    #region Popup

    public FontFamily PopupFont { get; private set; } = new("Meiryo");
    public double PopupMaxWidth { get; set; } = 700;
    public double PopupMaxHeight { get; set; } = 520;
    public double PopupMinWidth { get; set; } // = 0;
    public double PopupMinHeight { get; set; } // = 0;
    public bool PopupDynamicHeight { get; private set; } = true;
    public bool PopupDynamicWidth { get; private set; } = true;
    public bool FixedPopupPositioning { get; private set; } // = false;
    public bool FixedPopupRightPositioning { get; private set; } // = false;
    public double FixedPopupXPosition { get; set; } // = 0;
    public bool FixedPopupBottomPositioning { get; private set; } // = false;
    public double FixedPopupYPosition { get; set; } // = 0;
    public bool PopupFocusOnLookup { get; private set; } // = false;
    public bool DisableLookupsForNonJapaneseCharsInPopups { get; private set; } = true;
    public Brush PopupBackgroundColor { get; private set; } = new SolidColorBrush(Color.FromRgb(0, 0, 0))
    {
        Opacity = 0.8
    };
    public double PopupXOffset { get; set; } = 10;
    public double PopupYOffset { get; set; } = 20;
    public double PopupXOffsetForVerticalText { get; set; } = 60;
    public double PopupYOffsetForVerticalText { get; set; } // = 0;
    public bool PositionPopupLeftOfCursor { get; private set; } // = false;
    public bool PositionPopupAboveCursor { get; private set; } // = false;
    public bool PositionPopupLeftOfCursorForVerticalText { get; private set; } = true;
    public bool PositionPopupAboveCursorForVerticalText { get; private set; } // = false;
    public bool PopupFlipX { get; private set; } = true;
    public bool PopupFlipY { get; private set; } = true;
    public bool PopupFlipXForVerticalText { get; private set; } = true;
    public bool PopupFlipYForVerticalText { get; private set; } = true;
    public Brush PrimarySpellingColor { get; private set; } = Brushes.Chocolate;

    public double PrimarySpellingFontSize
    {
        get;
        set
        {
            field = value;
            // ReSharper disable once CompareOfFloatsByEqualityOperator
            if ((double)PopupContentGenerator.BoxedPrimarySpellingFontSize != value)
            {
                PopupContentGenerator.BoxedPrimarySpellingFontSize = value;
            }
        }
    } = 21;

    public Brush ReadingsColor { get; private set; } = Brushes.Goldenrod;

    public double ReadingsFontSize
    {
        get;
        set
        {
            field = value;
            // ReSharper disable once CompareOfFloatsByEqualityOperator
            if ((double)PopupContentGenerator.BoxedReadingsFontSize != value)
            {
                PopupContentGenerator.BoxedReadingsFontSize = value;
            }
        }
    } = 19;

    public Brush AlternativeSpellingsColor { get; private set; } = Brushes.LightYellow;

    public double AlternativeSpellingsFontSize
    {
        get;
        set
        {
            field = value;
            // ReSharper disable once CompareOfFloatsByEqualityOperator
            if ((double)PopupContentGenerator.BoxedAlternativeSpellingsFontSize != value)
            {
                PopupContentGenerator.BoxedAlternativeSpellingsFontSize = value;
            }
        }
    } = 17;

    public Brush DefinitionsColor { get; private set; } = Brushes.White;

    public double DefinitionsFontSize
    {
        get;
        set
        {
            field = value;
            // ReSharper disable once CompareOfFloatsByEqualityOperator
            if ((double)PopupContentGenerator.BoxedDefinitionsFontSize != value)
            {
                PopupContentGenerator.BoxedDefinitionsFontSize = value;
            }
        }
    } = 17;

    public Brush FrequencyColor { get; private set; } = Brushes.Yellow;

    public double FrequencyFontSize
    {
        get;
        set
        {
            field = value;
            // ReSharper disable once CompareOfFloatsByEqualityOperator
            if ((double)PopupContentGenerator.BoxedFrequencyFontSize != value)
            {
                PopupContentGenerator.BoxedFrequencyFontSize = value;
            }
        }
    } = 17;

    public Brush DeconjugationInfoColor { get; private set; } = Brushes.LightSteelBlue;

    public double DeconjugationInfoFontSize
    {
        get;
        set
        {
            field = value;
            // ReSharper disable once CompareOfFloatsByEqualityOperator
            if ((double)PopupContentGenerator.BoxedDeconjugationInfoFontSize != value)
            {
                PopupContentGenerator.BoxedDeconjugationInfoFontSize = value;
            }
        }
    } = 17;

    public Brush DictTypeColor { get; private set; } = Brushes.LightBlue;

    public double DictTypeFontSize
    {
        get;
        set
        {
            field = value;
            // ReSharper disable once CompareOfFloatsByEqualityOperator
            if ((double)PopupContentGenerator.BoxedDictTypeFontSize != value)
            {
                PopupContentGenerator.BoxedDictTypeFontSize = value;
            }
        }
    } = 15;

    public Brush AudioButtonColor { get; private set; } = Brushes.White;

    public double AudioButtonFontSize
    {
        get;
        set
        {
            field = value;
            // ReSharper disable once CompareOfFloatsByEqualityOperator
            if ((double)PopupContentGenerator.BoxedAudioButtonFontSize != value)
            {
                PopupContentGenerator.BoxedAudioButtonFontSize = value;
            }
        }
    } = 12;

    public Brush MiningButtonColor { get; private set; } = Brushes.White;

    public double MiningButtonFontSize
    {
        get;
        set
        {
            field = value;
            // ReSharper disable once CompareOfFloatsByEqualityOperator
            if ((double)PopupContentGenerator.BoxedMiningButtonFontSize != value)
            {
                PopupContentGenerator.BoxedMiningButtonFontSize = value;
            }
        }
    } = 12;

    public Brush SeparatorColor { get; private set; } = Brushes.White;
    public bool HideDictTabsWithNoResults { get; private set; } = true;
    public bool ShowDictionaryTabsInMiningMode { get; private set; } = true;

    public double PopupDictionaryTabFontSize
    {
        get;
        set
        {
            field = value;
            // ReSharper disable once CompareOfFloatsByEqualityOperator
            if ((double)PopupContentGenerator.BoxedPopupDictionaryTabFontSize != value)
            {
                PopupContentGenerator.BoxedPopupDictionaryTabFontSize = value;
            }
        }
    } = 12;

    public bool AutoEnableMiningModeForMouseMove { get; private set; } // = false;
    public double AutoEnableMiningModeForMouseMoveDelayInMilliseconds { get; private set; } = 2000;
    public bool AutoHidePopupIfMouseIsNotOverIt { get; private set; } // = false;
    public double AutoHidePopupIfMouseIsNotOverItDelayInMilliseconds { get; private set; } = 2000;
    public bool AutoLookupFirstTermWhenTextIsCopiedFromClipboard { get; private set; } // = false;
    public bool AutoLookupFirstTermWhenTextIsCopiedFromWebSocket { get; private set; } // = false;
    public bool AutoLookupFirstTermOnTextChangeOnlyWhenMainWindowIsMinimized { get; private set; } = true;
    public int PopupLookupDelay { get; private set; } // 0
    public MouseButton MineMouseButton { get; private set; } = MouseButton.Left;
    public MouseButton MinePrimarySpellingMouseButton { get; private set; } = MouseButton.Middle;

    #endregion

    #region Hotkeys

    public KeyGesture DisableHotkeysKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture MiningModeKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture PlayAudioKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture KanjiModeKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture NameModeKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture WordModeKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture OtherModeKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture AllModeKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture ClickAudioButtonKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture ShowManageDictionariesWindowKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture ShowManageFrequenciesWindowKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture ShowPreferencesWindowKeyGesture { get; private set; } = new(Key.L, ModifierKeys.Alt);
    public KeyGesture ShowAddNameWindowKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture ShowAddWordWindowKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture SearchWithBrowserKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture SearchWithAnkiConnectKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture MousePassThroughModeKeyGesture { get; private set; } = new(Key.T, ModifierKeys.Alt);
    public KeyGesture SteppedBacklogBackwardsKeyGesture { get; private set; } = new(Key.Left, ModifierKeys.Alt);
    public KeyGesture SteppedBacklogForwardsKeyGesture { get; private set; } = new(Key.Right, ModifierKeys.Alt);
    public KeyGesture InactiveLookupModeKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture MotivationKeyGesture { get; private set; } = new(Key.O, ModifierKeys.Alt);
    public KeyGesture ClosePopupKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture ShowStatsKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture NextDictKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture PreviousDictKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture AlwaysOnTopKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture TextBoxIsReadOnlyKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture CaptureTextFromClipboardKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture CaptureTextFromWebSocketKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture CaptureTextFromTsukikageWebSocketKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture ReconnectToWebSocketServerKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture ReconnectToTsukikageWebSocketKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture DeleteCurrentLineKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture ShowManageAudioSourcesWindowKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture ToggleMinimizedStateKeyGesture { get; private set; } = new(Key.F1, ModifierKeys.Alt);
    public KeyGesture SelectedTextToSpeechKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture ToggleAlwaysShowMainTextBoxCaretKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture MoveCaretLeftKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture MoveCaretRightKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture MoveCaretUpKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture MoveCaretDownKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture LookupTermAtCaretIndexKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture LookupFirstTermKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture LookupSelectedTextKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture SelectNextItemKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture SelectPreviousItemKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture ConfirmItemSelectionKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture ClickMiningButtonKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture ToggleVisibilityOfDictionaryTabsInMiningModeKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture ScrollUpKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture ScrollDownKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture MakeMainWindowOpaqueKeyGesture { get; private set; } = new(Key.F6, ModifierKeys.Alt);
    public KeyGesture BringMainWindowToTopKeyGesture { get; private set; } = new(Key.F7, ModifierKeys.Alt);
    public KeyGesture ToggleTextOnlyVisibleOnHoverKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    public KeyGesture OpenLastCreatedNoteInAnkiKeyGesture { get; private set; } = new(Key.None, ModifierKeys.Windows);
    #endregion

    #region Advanced

    public int MaxSearchLength { get; private set; } = 41;
    public int MaxNumResultsNotInMiningMode { get; private set; } = 7;

#pragma warning disable CA1056 // URI-like properties should not be strings
    public string SearchUrl { get; private set; } = "https://www.google.com/search?q={SearchTerm}&hl=ja";
#pragma warning restore CA1056 // URI-like properties should not be strings

    public string BrowserPath { get; private set; } = "";
    public bool DisableHotkeys { get; set; } // = false;
    public bool GlobalHotKeys { get; private set; } = true;
    public bool StopIncreasingTimeAndCharStatsWhenMinimized { get; private set; } // = false;
    public bool StripPunctuationBeforeCalculatingCharacterCount { get; private set; } = true;
    public bool MineToFileInsteadOfAnki { get; private set; } // = false;
    public bool AutoAdjustFontSizesOnResolutionChange { get; private set; } // = false;

    #endregion

    #region Implicit setting names
    private const string MainWindowOpacitySettingName = "MainWindowOpacity";
    private const string MainWindowFontSizeSettingName = "MainWindowFontSize";
    private const string MainWindowTopPositionSettingName = "MainWindowTopPosition";
    private const string MainWindowLeftPositionSettingName = "MainWindowLeftPosition";
    private const string PopupOpacitySettingName = "PopupOpacity";
    private const string MainWindowBackgroundColorSettingName = "MainWindowBackgroundColor";
    private const string MainWindowFontSettingName = "MainWindowFont";
    private const string MainWindowFontWeightSettingName = "MainWindowFontWeight";
    private const string PopupPositionRelativeToCursorSettingName = "PopupPositionRelativeToCursor";
    private const string PopupPositionRelativeToCursorForVerticalTextSettingName = "PopupPositionRelativeToCursorForVerticalText";
    private const string PopupFlipSettingName = "PopupFlip";
    private const string PopupFlipForVerticalTextSettingName = "PopupFlipForVerticalText";
    private const string LookupModeSettingName = "LookupMode";
    #endregion

    private static FontInfo[]? s_japaneseFonts;

    private SkinType Theme { get; set; } = SkinType.Dark;

    private ConfigManager()
    {
    }

    private static string ProtectApiKey(string key)
    {
        return key.Length is 0
            ? ""
            : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(key), null, DataProtectionScope.CurrentUser));
    }

    private static string UnprotectApiKey(string value)
    {
        try
        {
            return value.Length is 0
                ? ""
                : Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(value), null, DataProtectionScope.CurrentUser));
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            NotificationManager.Notify(NotificationLevel.Warning, "Could not read the saved LLM API key. Enter it again in Preferences.");
            return "";
        }
    }

    public static async Task ResetConfigs()
    {
        CoreConfigManager.Instance.CaptureTextFromWebSocket = false;
        CoreConfigManager.Instance.CaptureTextFromTsukikageWebsocket = false;
        await WebSocketUtils.ResetWebSocketConnections().ConfigureAwait(true);

        // ReSharper disable once UseAwaitUsing
        using SqliteConnection connection = ConfigDBManager.CreateReadWriteDBConnection();
        Instance.SaveBeforeClosing(connection);
        ConfigDBManager.DeleteAllSettingsFromProfile(connection, MainWindowTopPositionSettingName, MainWindowLeftPositionSettingName);

        ConfigManager newInstance = new();
        ConfigDBManager.InsertSetting(connection, nameof(Theme), newInstance.Theme.ToString());
        ConfigDBManager.InsertSetting(connection, nameof(StripPunctuationBeforeCalculatingCharacterCount), newInstance.StripPunctuationBeforeCalculatingCharacterCount.ToString());

        newInstance.Theme = Instance.Theme;
        newInstance.StripPunctuationBeforeCalculatingCharacterCount = Instance.StripPunctuationBeforeCalculatingCharacterCount;

        Instance = newInstance;
        CoreConfigManager.CreateNewCoreConfigManager();
        Instance.ApplyPreferences(connection, ConfigDBManager.GetAllConfigs(connection));
    }

    public void ApplyPreferences(SqliteConnection connection, Dictionary<string, string> configs)
    {
        CoreConfigManager coreConfigManager = CoreConfigManager.Instance;
        coreConfigManager.ApplyPreferences(connection, configs);

        using SqliteTransaction transaction = connection.BeginTransaction();

        bool upgradingLLMSettings = !configs.ContainsKey(nameof(LLMIntegration)) && configs.ContainsKey(nameof(LLMAddress));
        LLMAddress = ConfigDBManager.GetValueFromConfig(connection, configs, LLMClient.DefaultUrl, nameof(LLMAddress));
        LLMModel = ConfigDBManager.GetValueFromConfig(connection, configs, LLMClient.DefaultModel, nameof(LLMModel));
        LLMDefaultThinkingLevel = ConfigDBManager.GetValueEnumValueFromConfig(connection, configs, LLMClient.DefaultThinkingLevel, nameof(LLMDefaultThinkingLevel));
        LLMApiKey = UnprotectApiKey(ConfigDBManager.GetValueFromConfig(connection, configs, "", nameof(LLMApiKey)));
        LLMExplainPrompt = ConfigDBManager.GetValueFromConfig(connection, configs, LLMPrompt.DefaultTemplate, nameof(LLMExplainPrompt));
        bool previouslyUsedLLM = upgradingLLMSettings
            && (LLMAddress != LLMClient.DefaultUrl || LLMModel != LLMClient.DefaultModel || LLMApiKey.Length > 0
                || LLMExplainPrompt != LLMPrompt.DefaultTemplate || LLMChatDBUtils.HasChats(connection, ProfileUtils.CurrentProfileId));
        LLMIntegration = ConfigDBManager.GetValueFromConfig(connection, configs, previouslyUsedLLM, nameof(LLMIntegration));

        SkinType theme = ConfigDBManager.GetValueEnumValueFromConfig(connection, configs, Theme, nameof(Theme));
        if (theme != Theme)
        {
            Theme = theme;
            WindowsUtils.ChangeTheme(Theme);
            MainWindow.Instance.UpdateLayout();
        }

        if (coreConfigManager.CaptureTextFromClipboard)
        {
            WinApi.SubscribeToClipboardChanged(MainWindow.Instance.WindowHandle);
        }
        else
        {
            WinApi.UnsubscribeFromClipboardChanged(MainWindow.Instance.WindowHandle);
        }

        bool stripPunctuationBeforeCalculatingCharacterCount = StripPunctuationBeforeCalculatingCharacterCount;
        StripPunctuationBeforeCalculatingCharacterCount = ConfigDBManager.GetValueFromConfig(connection, configs, StripPunctuationBeforeCalculatingCharacterCount, nameof(StripPunctuationBeforeCalculatingCharacterCount));
        if (stripPunctuationBeforeCalculatingCharacterCount != StripPunctuationBeforeCalculatingCharacterCount)
        {
            BacklogUtils.RecalculateCharacterCountStats();
        }

        LookupOnClickMouseButton = ConfigDBManager.GetValueEnumValueFromConfig(connection, configs, LookupOnClickMouseButton, nameof(LookupOnClickMouseButton));
        MiningModeMouseButton = ConfigDBManager.GetValueEnumValueFromConfig(connection, configs, MiningModeMouseButton, nameof(MiningModeMouseButton));

        MouseButton mineMouseButton = ConfigDBManager.GetValueEnumValueFromConfig(connection, configs, MineMouseButton, nameof(MineMouseButton));
        MouseButton minePrimarySpellingMouseButton = ConfigDBManager.GetValueEnumValueFromConfig(connection, configs, MinePrimarySpellingMouseButton, nameof(MinePrimarySpellingMouseButton));
        if (mineMouseButton == minePrimarySpellingMouseButton)
        {
            if (minePrimarySpellingMouseButton == MouseButton.Left)
            {
                minePrimarySpellingMouseButton = MouseButton.Middle;
            }
            else
            {
                mineMouseButton = MouseButton.Left;
            }
        }

        MineMouseButton = mineMouseButton;
        MinePrimarySpellingMouseButton = minePrimarySpellingMouseButton;

        MainWindowTextVerticalAlignment = ConfigDBManager.GetValueEnumValueFromConfig(connection, configs, MainWindowTextVerticalAlignment, nameof(MainWindowTextVerticalAlignment));
        MainWindow.Instance.MainTextBox.VerticalContentAlignment = MainWindowTextVerticalAlignment;

        AutoAdjustFontSizesOnResolutionChange = ConfigDBManager.GetValueFromConfig(connection, configs, AutoAdjustFontSizesOnResolutionChange, nameof(AutoAdjustFontSizesOnResolutionChange));
        EnableMiningModeForDelayedLookups = ConfigDBManager.GetValueFromConfig(connection, configs, EnableMiningModeForDelayedLookups, nameof(EnableMiningModeForDelayedLookups));
        HighlightLongestMatch = ConfigDBManager.GetValueFromConfig(connection, configs, HighlightLongestMatch, nameof(HighlightLongestMatch));
        AutoPlayAudio = ConfigDBManager.GetValueFromConfig(connection, configs, AutoPlayAudio, nameof(AutoPlayAudio));
        GlobalHotKeys = ConfigDBManager.GetValueFromConfig(connection, configs, GlobalHotKeys, nameof(GlobalHotKeys));
        StopIncreasingTimeAndCharStatsWhenMinimized = ConfigDBManager.GetValueFromConfig(connection, configs, StopIncreasingTimeAndCharStatsWhenMinimized, nameof(StopIncreasingTimeAndCharStatsWhenMinimized));
        MineToFileInsteadOfAnki = ConfigDBManager.GetValueFromConfig(connection, configs, MineToFileInsteadOfAnki, nameof(MineToFileInsteadOfAnki));
        AlwaysOnTop = ConfigDBManager.GetValueFromConfig(connection, configs, AlwaysOnTop, nameof(AlwaysOnTop));
        MainWindow.Instance.Topmost = AlwaysOnTop;

        RequireLookupKeyPress = ConfigDBManager.GetValueFromConfig(connection, configs, RequireLookupKeyPress, nameof(RequireLookupKeyPress));
        DisableHotkeys = ConfigDBManager.GetValueFromConfig(connection, configs, DisableHotkeys, nameof(DisableHotkeys));

        Focusable = ConfigDBManager.GetValueFromConfig(connection, configs, Focusable, nameof(Focusable));
        if (Focusable)
        {
            WinApi.AllowActivation(MainWindow.Instance.WindowHandle);
        }
        else
        {
            WinApi.PreventActivation(MainWindow.Instance.WindowHandle);
        }

        RestoreFocusToPreviouslyActiveWindow = ConfigDBManager.GetValueFromConfig(connection, configs, RestoreFocusToPreviouslyActiveWindow, nameof(RestoreFocusToPreviouslyActiveWindow));
        PopupFocusOnLookup = ConfigDBManager.GetValueFromConfig(connection, configs, PopupFocusOnLookup, nameof(PopupFocusOnLookup));
        DisableLookupsForNonJapaneseCharsInPopups = ConfigDBManager.GetValueFromConfig(connection, configs, DisableLookupsForNonJapaneseCharsInPopups, nameof(DisableLookupsForNonJapaneseCharsInPopups));
        FixedPopupPositioning = ConfigDBManager.GetValueFromConfig(connection, configs, FixedPopupPositioning, nameof(FixedPopupPositioning));
        FixedPopupRightPositioning = ConfigDBManager.GetValueFromConfig(connection, configs, FixedPopupRightPositioning, nameof(FixedPopupRightPositioning));
        FixedPopupBottomPositioning = ConfigDBManager.GetValueFromConfig(connection, configs, FixedPopupBottomPositioning, nameof(FixedPopupBottomPositioning));
        ChangeMainWindowBackgroundOpacityOnUnhover = ConfigDBManager.GetValueFromConfig(connection, configs, ChangeMainWindowBackgroundOpacityOnUnhover, nameof(ChangeMainWindowBackgroundOpacityOnUnhover));
        TextOnlyVisibleOnHover = ConfigDBManager.GetValueFromConfig(connection, configs, TextOnlyVisibleOnHover, nameof(TextOnlyVisibleOnHover));
        BlurTextOnUnhover = ConfigDBManager.GetValueFromConfig(connection, configs, BlurTextOnUnhover, nameof(BlurTextOnUnhover));
        AutoPauseOrResumeMpvOnHoverChange = ConfigDBManager.GetValueFromConfig(connection, configs, AutoPauseOrResumeMpvOnHoverChange, nameof(AutoPauseOrResumeMpvOnHoverChange));
        OnlyCaptureTextWithJapaneseChars = ConfigDBManager.GetValueFromConfig(connection, configs, OnlyCaptureTextWithJapaneseChars, nameof(OnlyCaptureTextWithJapaneseChars));
        DisableLookupsForNonJapaneseCharsInMainWindow = ConfigDBManager.GetValueFromConfig(connection, configs, DisableLookupsForNonJapaneseCharsInMainWindow, nameof(DisableLookupsForNonJapaneseCharsInMainWindow));
        MainWindowFocusOnHover = ConfigDBManager.GetValueFromConfig(connection, configs, MainWindowFocusOnHover, nameof(MainWindowFocusOnHover));
        ShowMainWindowBorderOnFocus = ConfigDBManager.GetValueFromConfig(connection, configs, false, nameof(ShowMainWindowBorderOnFocus));
        MainWindow.Instance.UpdateFocusBorder();
        SteppedBacklogWithMouseWheel = ConfigDBManager.GetValueFromConfig(connection, configs, SteppedBacklogWithMouseWheel, nameof(SteppedBacklogWithMouseWheel));
        MainWindowDynamicHeight = ConfigDBManager.GetValueFromConfig(connection, configs, MainWindowDynamicHeight, nameof(MainWindowDynamicHeight));
        MainWindowDynamicWidth = ConfigDBManager.GetValueFromConfig(connection, configs, MainWindowDynamicWidth, nameof(MainWindowDynamicWidth));
        PopupDynamicHeight = ConfigDBManager.GetValueFromConfig(connection, configs, PopupDynamicHeight, nameof(PopupDynamicHeight));
        PopupDynamicWidth = ConfigDBManager.GetValueFromConfig(connection, configs, PopupDynamicWidth, nameof(PopupDynamicWidth));
        HideDictTabsWithNoResults = ConfigDBManager.GetValueFromConfig(connection, configs, HideDictTabsWithNoResults, nameof(HideDictTabsWithNoResults));
        AutoHidePopupIfMouseIsNotOverIt = ConfigDBManager.GetValueFromConfig(connection, configs, AutoHidePopupIfMouseIsNotOverIt, nameof(AutoHidePopupIfMouseIsNotOverIt));
        AutoEnableMiningModeForMouseMove = ConfigDBManager.GetValueFromConfig(connection, configs, AutoEnableMiningModeForMouseMove, nameof(AutoEnableMiningModeForMouseMove));
        AutoLookupFirstTermWhenTextIsCopiedFromClipboard = ConfigDBManager.GetValueFromConfig(connection, configs, AutoLookupFirstTermWhenTextIsCopiedFromClipboard, nameof(AutoLookupFirstTermWhenTextIsCopiedFromClipboard));
        AutoLookupFirstTermWhenTextIsCopiedFromWebSocket = ConfigDBManager.GetValueFromConfig(connection, configs, AutoLookupFirstTermWhenTextIsCopiedFromWebSocket, nameof(AutoLookupFirstTermWhenTextIsCopiedFromWebSocket));
        AutoLookupFirstTermOnTextChangeOnlyWhenMainWindowIsMinimized = ConfigDBManager.GetValueFromConfig(connection, configs, AutoLookupFirstTermOnTextChangeOnlyWhenMainWindowIsMinimized, nameof(AutoLookupFirstTermOnTextChangeOnlyWhenMainWindowIsMinimized));
        ShowDictionaryTabsInMiningMode = ConfigDBManager.GetValueFromConfig(connection, configs, ShowDictionaryTabsInMiningMode, nameof(ShowDictionaryTabsInMiningMode));

        TextBoxIsReadOnly = ConfigDBManager.GetValueFromConfig(connection, configs, TextBoxIsReadOnly, nameof(TextBoxIsReadOnly));
        MainWindow.Instance.MainTextBox.SetIsReadOnly(TextBoxIsReadOnly);

        AlwaysShowMainTextBoxCaret = ConfigDBManager.GetValueFromConfig(connection, configs, AlwaysShowMainTextBoxCaret, nameof(AlwaysShowMainTextBoxCaret));
        MainWindow.Instance.MainTextBox.IsReadOnlyCaretVisible = AlwaysShowMainTextBoxCaret;

        HorizontallyCenterMainWindowText = ConfigDBManager.GetValueFromConfig(connection, configs, HorizontallyCenterMainWindowText, nameof(HorizontallyCenterMainWindowText));
        MainWindow.Instance.MainTextBox.HorizontalContentAlignment = HorizontallyCenterMainWindowText
            ? HorizontalAlignment.Center
            : HorizontalAlignment.Left;

        MaxBacklogCapacity = ConfigDBManager.GetValueFromConfig(connection, configs, MaxBacklogCapacity, nameof(MaxBacklogCapacity));
        if (MaxBacklogCapacity is 0)
        {
            BacklogUtils.ClearBacklog();
        }
        else
        {
            BacklogUtils.TrimBacklog();
        }

        bool alwaysShowBacklog = ConfigDBManager.GetValueFromConfig(connection, configs, AlwaysShowBacklog, nameof(AlwaysShowBacklog));
        TextBox mainTextBox = MainWindow.Instance.MainTextBox;
        if (alwaysShowBacklog && MaxBacklogCapacity is not 0)
        {
            string allBacklogText = BacklogUtils.AllBacklogText;
            if (mainTextBox.Text != allBacklogText)
            {
                mainTextBox.Text = allBacklogText;
                mainTextBox.CaretIndex = mainTextBox.Text.Length;
                mainTextBox.ScrollToEnd();
                MainWindow.Instance.UpdatePosition();
            }
        }
        else if (AlwaysShowBacklog && MaxBacklogCapacity is not 0)
        {
            BacklogUtils.ShowLastBacklogItem();
        }

        AlwaysShowBacklog = alwaysShowBacklog;

        AutoSaveBacklogBeforeClosing = ConfigDBManager.GetValueFromConfig(connection, configs, AutoSaveBacklogBeforeClosing, nameof(AutoSaveBacklogBeforeClosing));
        AutoSaveSessionStatsBeforeClosing = ConfigDBManager.GetValueFromConfig(connection, configs, AutoSaveSessionStatsBeforeClosing, nameof(AutoSaveSessionStatsBeforeClosing));
        if (AutoSaveBacklogBeforeClosing || AutoSaveSessionStatsBeforeClosing)
        {
            BacklogUtils.InitializeOrRestartBacklogTimer();
        }
        else
        {
            BacklogUtils.StopBacklogTimer();
        }

        SaveBacklogTimestamps = ConfigDBManager.GetValueFromConfig(connection, configs, SaveBacklogTimestamps, nameof(SaveBacklogTimestamps));
        TextToSpeechOnTextChange = ConfigDBManager.GetValueFromConfig(connection, configs, TextToSpeechOnTextChange, nameof(TextToSpeechOnTextChange));
        HidePopupsOnTextChange = ConfigDBManager.GetValueFromConfig(connection, configs, HidePopupsOnTextChange, nameof(HidePopupsOnTextChange));
        DiscardIdenticalText = ConfigDBManager.GetValueFromConfig(connection, configs, DiscardIdenticalText, nameof(DiscardIdenticalText));

        bool oldDiscardIdenticalTextAllBacklogValue = DiscardIdenticalTextAllBacklog;
        DiscardIdenticalTextAllBacklog = ConfigDBManager.GetValueFromConfig(connection, configs, DiscardIdenticalTextAllBacklog, nameof(DiscardIdenticalTextAllBacklog));
        if (oldDiscardIdenticalTextAllBacklogValue != DiscardIdenticalTextAllBacklog)
        {
            if (DiscardIdenticalTextAllBacklog)
            {
                BacklogUtils.UpdateBacklogTextCounts();
            }
            else
            {
                BacklogUtils.ClearBacklogTextCounts();
            }
        }

        MergeSequentialTextsWhenTheyMatch = ConfigDBManager.GetValueFromConfig(connection, configs, MergeSequentialTextsWhenTheyMatch, nameof(MergeSequentialTextsWhenTheyMatch));
        AllowPartialMatchingForTextMerge = ConfigDBManager.GetValueFromConfig(connection, configs, AllowPartialMatchingForTextMerge, nameof(AllowPartialMatchingForTextMerge));

        HideAllTitleBarButtonsWhenMouseIsNotOverTitleBar = ConfigDBManager.GetValueFromConfig(connection, configs, HideAllTitleBarButtonsWhenMouseIsNotOverTitleBar, nameof(HideAllTitleBarButtonsWhenMouseIsNotOverTitleBar));
        MainWindow.Instance.ChangeVisibilityOfTitleBarButtons();

        MainTextBoxDropShadowEffectShadowDepth = ConfigDBManager.GetValueFromConfig(connection, configs, MainTextBoxDropShadowEffectShadowDepth, nameof(MainTextBoxDropShadowEffectShadowDepth));
        MainTextBoxDropShadowEffectDirection = ConfigDBManager.GetValueFromConfig(connection, configs, MainTextBoxDropShadowEffectDirection, nameof(MainTextBoxDropShadowEffectDirection));
        MainTextBoxDropShadowEffectBlurRadius = ConfigDBManager.GetValueFromConfig(connection, configs, MainTextBoxDropShadowEffectBlurRadius, nameof(MainTextBoxDropShadowEffectBlurRadius));
        MainTextBoxDropShadowEffectBlurOpacity = ConfigDBManager.GetValueFromConfig(connection, configs, MainTextBoxDropShadowEffectBlurOpacity, nameof(MainTextBoxDropShadowEffectBlurOpacity));
        MainTextBoxDropShadowEffectColor = ConfigUtils.GetColorFromConfig(connection, configs, MainTextBoxDropShadowEffectColor, nameof(MainTextBoxDropShadowEffectColor));

        MainTextBoxEffect = ConfigDBManager.GetValueEnumValueFromConfig(connection, configs, MainTextBoxEffect, nameof(MainTextBoxEffect));
        EffectWrapper mainTextBoxEffectWrapper = MainWindow.Instance.MainTextBoxEffectWrapper;
        double mainTextBoxEffectOpacity = MainTextBoxDropShadowEffectBlurOpacity / 100.0;
        if (mainTextBoxEffectWrapper.EffectMode != MainTextBoxEffect
            // ReSharper disable once CompareOfFloatsByEqualityOperator
            || mainTextBoxEffectWrapper.ShadowDirection != MainTextBoxDropShadowEffectDirection
            // ReSharper disable once CompareOfFloatsByEqualityOperator
            || mainTextBoxEffectWrapper.EffectBlurRadius != MainTextBoxDropShadowEffectBlurRadius
            // ReSharper disable once CompareOfFloatsByEqualityOperator
            || mainTextBoxEffectWrapper.EffectShadowDepth != MainTextBoxDropShadowEffectShadowDepth
            // ReSharper disable once CompareOfFloatsByEqualityOperator
            || mainTextBoxEffectWrapper.EffectOpacity != mainTextBoxEffectOpacity
            || mainTextBoxEffectWrapper.EffectColor != MainTextBoxDropShadowEffectColor)
        {
            mainTextBoxEffectWrapper.EffectMode = MainTextBoxEffect;
            mainTextBoxEffectWrapper.ShadowDirection = MainTextBoxDropShadowEffectDirection;
            mainTextBoxEffectWrapper.EffectBlurRadius = MainTextBoxDropShadowEffectBlurRadius;
            mainTextBoxEffectWrapper.EffectShadowDepth = MainTextBoxDropShadowEffectShadowDepth;
            mainTextBoxEffectWrapper.EffectOpacity = mainTextBoxEffectOpacity;
            mainTextBoxEffectWrapper.EffectColor = MainTextBoxDropShadowEffectColor;
            mainTextBoxEffectWrapper.RebuildEffects();
        }

        MainWindowLookupDelay = ConfigDBManager.GetValueFromConfig(connection, configs, MainWindowLookupDelay, nameof(MainWindowLookupDelay));
        PopupLookupDelay = ConfigDBManager.GetValueFromConfig(connection, configs, PopupLookupDelay, nameof(PopupLookupDelay));
        MaxSearchLength = ConfigDBManager.GetValueFromConfig(connection, configs, MaxSearchLength, nameof(MaxSearchLength));
        PrimarySpellingFontSize = ConfigDBManager.GetValueFromConfig(connection, configs, PrimarySpellingFontSize, nameof(PrimarySpellingFontSize));
        ReadingsFontSize = ConfigDBManager.GetValueFromConfig(connection, configs, ReadingsFontSize, nameof(ReadingsFontSize));
        AlternativeSpellingsFontSize = ConfigDBManager.GetValueFromConfig(connection, configs, AlternativeSpellingsFontSize, nameof(AlternativeSpellingsFontSize));
        DefinitionsFontSize = ConfigDBManager.GetValueFromConfig(connection, configs, DefinitionsFontSize, nameof(DefinitionsFontSize));
        FrequencyFontSize = ConfigDBManager.GetValueFromConfig(connection, configs, FrequencyFontSize, nameof(FrequencyFontSize));
        DeconjugationInfoFontSize = ConfigDBManager.GetValueFromConfig(connection, configs, DeconjugationInfoFontSize, nameof(DeconjugationInfoFontSize));
        DictTypeFontSize = ConfigDBManager.GetValueFromConfig(connection, configs, DictTypeFontSize, nameof(DictTypeFontSize));
        AudioButtonFontSize = ConfigDBManager.GetValueFromConfig(connection, configs, AudioButtonFontSize, nameof(AudioButtonFontSize));
        MiningButtonFontSize = ConfigDBManager.GetValueFromConfig(connection, configs, MiningButtonFontSize, nameof(MiningButtonFontSize));
        MaxDelayBetweenCopiesForMergingMatchingSequentialTextsInMilliseconds = ConfigDBManager.GetValueFromConfig(connection, configs, MaxDelayBetweenCopiesForMergingMatchingSequentialTextsInMilliseconds, nameof(MaxDelayBetweenCopiesForMergingMatchingSequentialTextsInMilliseconds));
        MaxTextLengthToCapture = ConfigDBManager.GetValueFromConfig(connection, configs, MaxTextLengthToCapture, nameof(MaxTextLengthToCapture));
        MaxNumResultsNotInMiningMode = ConfigDBManager.GetValueFromConfig(connection, configs, MaxNumResultsNotInMiningMode, nameof(MaxNumResultsNotInMiningMode));

        TextBoxUseCustomLineHeight = ConfigDBManager.GetValueFromConfig(connection, configs, TextBoxUseCustomLineHeight, nameof(TextBoxUseCustomLineHeight));
        TextBoxCustomLineHeight = ConfigDBManager.GetValueFromConfig(connection, configs, TextBoxCustomLineHeight, nameof(TextBoxCustomLineHeight));
        if (TextBoxUseCustomLineHeight)
        {
            MainWindow.Instance.MainTextBox.SetValue(TextBlock.LineStackingStrategyProperty, LineStackingStrategy.BlockLineHeight);
            MainWindow.Instance.MainTextBox.SetValue(TextBlock.LineHeightProperty, TextBoxCustomLineHeight);
        }
        else
        {
            MainWindow.Instance.MainTextBox.SetValue(TextBlock.LineStackingStrategyProperty, LineStackingStrategy.MaxHeight);
            MainWindow.Instance.MainTextBox.SetValue(TextBlock.LineHeightProperty, double.NaN);
        }

        PopupDictionaryTabFontSize = ConfigDBManager.GetValueFromConfig(connection, configs, PopupDictionaryTabFontSize, nameof(PopupDictionaryTabFontSize));

        AutoHidePopupIfMouseIsNotOverItDelayInMilliseconds = ConfigDBManager.GetValueFromConfig(connection, configs, AutoHidePopupIfMouseIsNotOverItDelayInMilliseconds, nameof(AutoHidePopupIfMouseIsNotOverItDelayInMilliseconds));
        MainWindow.Instance.PopupAutoHideTimer.IsEnabled = false;
        MainWindow.Instance.PopupAutoHideTimer.Interval = TimeSpan.FromMilliseconds(AutoHidePopupIfMouseIsNotOverItDelayInMilliseconds);

        AutoEnableMiningModeForMouseMoveDelayInMilliseconds = ConfigDBManager.GetValueFromConfig(connection, configs, AutoEnableMiningModeForMouseMoveDelayInMilliseconds, nameof(AutoEnableMiningModeForMouseMoveDelayInMilliseconds));

        DpiScale dpi = WindowsUtils.Dpi;

        PopupXOffset = ConfigDBManager.GetValueFromConfig(connection, configs, PopupXOffset, nameof(PopupXOffset));
        WindowsUtils.DpiAwareXOffset = PopupXOffset * dpi.DpiScaleX;

        PopupYOffset = ConfigDBManager.GetValueFromConfig(connection, configs, PopupYOffset, nameof(PopupYOffset));
        WindowsUtils.DpiAwareYOffset = PopupYOffset * dpi.DpiScaleY;

        PopupXOffsetForVerticalText = ConfigDBManager.GetValueFromConfig(connection, configs, PopupXOffsetForVerticalText, nameof(PopupXOffsetForVerticalText));
        WindowsUtils.DpiAwareXOffsetForVerticalText = PopupXOffsetForVerticalText * dpi.DpiScaleX;

        PopupYOffsetForVerticalText = ConfigDBManager.GetValueFromConfig(connection, configs, PopupYOffsetForVerticalText, nameof(PopupYOffsetForVerticalText));
        WindowsUtils.DpiAwareYOffsetForVerticalText = PopupYOffsetForVerticalText * dpi.DpiScaleY;

        PopupMaxWidth = ConfigDBManager.GetValueFromConfig(connection, configs, PopupMaxWidth, nameof(PopupMaxWidth));
        PopupMaxHeight = ConfigDBManager.GetValueFromConfig(connection, configs, PopupMaxHeight, nameof(PopupMaxHeight));
        PopupMinWidth = ConfigDBManager.GetValueFromConfig(connection, configs, PopupMinWidth, nameof(PopupMinWidth));
        PopupMinHeight = ConfigDBManager.GetValueFromConfig(connection, configs, PopupMinHeight, nameof(PopupMinHeight));

        FixedPopupXPosition = ConfigDBManager.GetValueFromConfig(connection, configs, FixedPopupXPosition, nameof(FixedPopupXPosition));
        FixedPopupYPosition = ConfigDBManager.GetValueFromConfig(connection, configs, FixedPopupYPosition, nameof(FixedPopupYPosition));

        MainWindow.Instance.OpacitySlider.Value = ConfigDBManager.GetValueFromConfig(connection, configs, MainWindow.Instance.OpacitySlider.Value, MainWindowOpacitySettingName);
        MainWindow.Instance.FontSizeSlider.Value = ConfigDBManager.GetValueFromConfig(connection, configs, MainWindow.Instance.FontSizeSlider.Value, MainWindowFontSizeSettingName);
        MainWindowBackgroundOpacityOnUnhover = ConfigDBManager.GetValueFromConfig(connection, configs, MainWindowBackgroundOpacityOnUnhover, nameof(MainWindowBackgroundOpacityOnUnhover));

        MainWindowHeight = ConfigDBManager.GetValueFromConfig(connection, configs, MainWindowHeight, nameof(MainWindowHeight));
        MainWindowWidth = ConfigDBManager.GetValueFromConfig(connection, configs, MainWindowWidth, nameof(MainWindowWidth));
        MainWindowMaxDynamicWidth = ConfigDBManager.GetValueFromConfig(connection, configs, MainWindowMaxDynamicWidth, nameof(MainWindowMaxDynamicWidth));
        MainWindowMaxDynamicHeight = ConfigDBManager.GetValueFromConfig(connection, configs, MainWindowMaxDynamicHeight, nameof(MainWindowMaxDynamicHeight));
        MainWindowMinDynamicWidth = ConfigDBManager.GetValueFromConfig(connection, configs, MainWindowMinDynamicWidth, nameof(MainWindowMinDynamicWidth));
        MainWindowMinDynamicHeight = ConfigDBManager.GetValueFromConfig(connection, configs, MainWindowMinDynamicHeight, nameof(MainWindowMinDynamicHeight));
        MainWindow.Instance.SetSizeToContent(MainWindowDynamicWidth, MainWindowDynamicHeight, MainWindowMaxDynamicWidth, MainWindowMaxDynamicHeight, MainWindowMinDynamicWidth, MainWindowMinDynamicHeight, MainWindowWidth, MainWindowHeight);
        MainWindow.Instance.WidthBeforeResolutionChange = MainWindowWidth;
        MainWindow.Instance.HeightBeforeResolutionChange = MainWindowHeight;

        double mainWindowTop = ConfigDBManager.GetValueFromConfig(connection, configs, MainWindow.Instance.Top, MainWindowTopPositionSettingName);
        double mainWindowLeft = ConfigDBManager.GetValueFromConfig(connection, configs, MainWindow.Instance.Left, MainWindowLeftPositionSettingName);
        WinApi.MoveWindowToPosition(MainWindow.Instance.WindowHandle, mainWindowLeft, mainWindowTop);

        MainWindow.Instance.TopPositionBeforeResolutionChange = MainWindow.Instance.Top;
        MainWindow.Instance.LeftPositionBeforeResolutionChange = MainWindow.Instance.Left;

        RepositionMainWindowOnTextChangeByBottomPosition = ConfigDBManager.GetValueFromConfig(connection, configs, RepositionMainWindowOnTextChangeByBottomPosition, nameof(RepositionMainWindowOnTextChangeByBottomPosition));
        RepositionMainWindowOnTextChangeByRightPosition = ConfigDBManager.GetValueFromConfig(connection, configs, RepositionMainWindowOnTextChangeByRightPosition, nameof(RepositionMainWindowOnTextChangeByRightPosition));
        MainWindowFixedBottomPosition = ConfigDBManager.GetValueFromConfig(connection, configs, MainWindowFixedBottomPosition, nameof(MainWindowFixedBottomPosition));
        MainWindowFixedRightPosition = ConfigDBManager.GetValueFromConfig(connection, configs, MainWindowFixedRightPosition, nameof(MainWindowFixedRightPosition));
        MainWindow.Instance.UpdatePosition();

        MainWindow.Instance.UpdateTextVisibility(MainWindow.Instance.IsMouseOver || PreferencesWindow.IsItVisible());

        // MAKE SURE YOU FREEZE ANY NEW FREEZABLE OBJECTS YOU ADD
        // OR THE PROGRAM WILL CRASH AND BURN
        MainWindowTextColor = ConfigUtils.GetFrozenBrushFromConfig(connection, configs, MainWindowTextColor, nameof(MainWindowTextColor));
        MainWindowBacklogTextColor = ConfigUtils.GetFrozenBrushFromConfig(connection, configs, MainWindowBacklogTextColor, nameof(MainWindowBacklogTextColor));

        MainWindow.Instance.MainTextBox.Foreground = MaxBacklogCapacity is 0 || AlwaysShowBacklog || MainWindow.Instance.MainTextBox.Text == (BacklogUtils.LastItem ?? "")
            ? MainWindowTextColor
            : MainWindowBacklogTextColor;

        MainWindow.Instance.MainTextBox.CaretBrush = MainWindowTextColor;

        PrimarySpellingColor = ConfigUtils.GetFrozenBrushFromConfig(connection, configs, PrimarySpellingColor, nameof(PrimarySpellingColor));
        ReadingsColor = ConfigUtils.GetFrozenBrushFromConfig(connection, configs, ReadingsColor, nameof(ReadingsColor));
        AlternativeSpellingsColor = ConfigUtils.GetFrozenBrushFromConfig(connection, configs, AlternativeSpellingsColor, nameof(AlternativeSpellingsColor));
        DefinitionsColor = ConfigUtils.GetFrozenBrushFromConfig(connection, configs, DefinitionsColor, nameof(DefinitionsColor));
        FrequencyColor = ConfigUtils.GetFrozenBrushFromConfig(connection, configs, FrequencyColor, nameof(FrequencyColor));
        DeconjugationInfoColor = ConfigUtils.GetFrozenBrushFromConfig(connection, configs, DeconjugationInfoColor, nameof(DeconjugationInfoColor));
        SeparatorColor = ConfigUtils.GetFrozenBrushFromConfig(connection, configs, SeparatorColor, nameof(SeparatorColor));
        DictTypeColor = ConfigUtils.GetFrozenBrushFromConfig(connection, configs, DictTypeColor, nameof(DictTypeColor));
        AudioButtonColor = ConfigUtils.GetFrozenBrushFromConfig(connection, configs, AudioButtonColor, nameof(AudioButtonColor));
        MiningButtonColor = ConfigUtils.GetFrozenBrushFromConfig(connection, configs, MiningButtonColor, nameof(MiningButtonColor));

        HighlightColor = ConfigUtils.GetFrozenBrushFromConfig(connection, configs, HighlightColor, nameof(HighlightColor));
        MainWindow.Instance.MainTextBox.SelectionBrush = HighlightColor;

        double popupBackgroundColorOpacity = ConfigDBManager.GetValueFromConfig(connection, configs, 80.0, PopupOpacitySettingName) / 100;
        PopupBackgroundColor = ConfigUtils.GetFrozenBrushFromConfig(connection, configs, PopupBackgroundColor, popupBackgroundColorOpacity, nameof(PopupBackgroundColor));

        MainWindow.Instance.Background = ConfigUtils.GetBrushFromConfig(connection, configs, MainWindow.Instance.Background, MainWindowBackgroundColorSettingName);

        MainWindow.Instance.Background.Opacity = ChangeMainWindowBackgroundOpacityOnUnhover && !MainWindow.Instance.IsMouseOver && !PreferencesWindow.IsItVisible()
            ? MainWindowBackgroundOpacityOnUnhover / 100
            : MainWindow.Instance.OpacitySlider.Value / 100;

        WinApi.UnregisterAllGlobalHotKeys(MainWindow.Instance.WindowHandle);
        KeyGestureUtils.GlobalKeyGestureNameToKeyGestureDict.Clear();

        if ((!StopIncreasingTimeAndCharStatsWhenMinimized || MainWindow.Instance.WindowState is not WindowState.Minimized)
            && (coreConfigManager.CaptureTextFromClipboard || coreConfigManager.CaptureTextFromWebSocket || coreConfigManager.CaptureTextFromTsukikageWebsocket)
            && MainWindow.Instance.MainTextBox.Text.Length > 0)
        {
            StatsUtils.StartTimeStatStopWatch();
        }
        else
        {
            StatsUtils.StopTimeStatStopWatch();
        }

        DisableHotkeysKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(DisableHotkeysKeyGesture), DisableHotkeysKeyGesture);
        MiningModeKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(MiningModeKeyGesture), MiningModeKeyGesture);
        PlayAudioKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(PlayAudioKeyGesture), PlayAudioKeyGesture);
        KanjiModeKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(KanjiModeKeyGesture), KanjiModeKeyGesture);
        NameModeKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(NameModeKeyGesture), NameModeKeyGesture);
        WordModeKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(WordModeKeyGesture), WordModeKeyGesture);
        OtherModeKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(OtherModeKeyGesture), OtherModeKeyGesture);
        AllModeKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(AllModeKeyGesture), AllModeKeyGesture);
        ClickAudioButtonKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(ClickAudioButtonKeyGesture), ClickAudioButtonKeyGesture);
        LookupKeyKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(LookupKeyKeyGesture), LookupKeyKeyGesture);
        ClosePopupKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(ClosePopupKeyGesture), ClosePopupKeyGesture);
        ShowStatsKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(ShowStatsKeyGesture), ShowStatsKeyGesture);
        NextDictKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(NextDictKeyGesture), NextDictKeyGesture);
        PreviousDictKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(PreviousDictKeyGesture), PreviousDictKeyGesture);
        ToggleVisibilityOfDictionaryTabsInMiningModeKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(ToggleVisibilityOfDictionaryTabsInMiningModeKeyGesture), ToggleVisibilityOfDictionaryTabsInMiningModeKeyGesture);
        ScrollUpKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(ScrollUpKeyGesture), ScrollUpKeyGesture);
        ScrollDownKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(ScrollDownKeyGesture), ScrollDownKeyGesture);
        MakeMainWindowOpaqueKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(MakeMainWindowOpaqueKeyGesture), MakeMainWindowOpaqueKeyGesture);
        BringMainWindowToTopKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(BringMainWindowToTopKeyGesture), BringMainWindowToTopKeyGesture);
        ToggleTextOnlyVisibleOnHoverKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(ToggleTextOnlyVisibleOnHoverKeyGesture), ToggleTextOnlyVisibleOnHoverKeyGesture);
        OpenLastCreatedNoteInAnkiKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(OpenLastCreatedNoteInAnkiKeyGesture), OpenLastCreatedNoteInAnkiKeyGesture);
        AlwaysOnTopKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(AlwaysOnTopKeyGesture), AlwaysOnTopKeyGesture);
        TextBoxIsReadOnlyKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(TextBoxIsReadOnlyKeyGesture), TextBoxIsReadOnlyKeyGesture);
        ToggleAlwaysShowMainTextBoxCaretKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(ToggleAlwaysShowMainTextBoxCaretKeyGesture), ToggleAlwaysShowMainTextBoxCaretKeyGesture);
        MoveCaretLeftKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(MoveCaretLeftKeyGesture), MoveCaretLeftKeyGesture);
        MoveCaretRightKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(MoveCaretRightKeyGesture), MoveCaretRightKeyGesture);
        MoveCaretUpKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(MoveCaretUpKeyGesture), MoveCaretUpKeyGesture);
        MoveCaretDownKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(MoveCaretDownKeyGesture), MoveCaretDownKeyGesture);
        LookupTermAtCaretIndexKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(LookupTermAtCaretIndexKeyGesture), LookupTermAtCaretIndexKeyGesture);
        LookupFirstTermKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(LookupFirstTermKeyGesture), LookupFirstTermKeyGesture);
        LookupSelectedTextKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(LookupSelectedTextKeyGesture), LookupSelectedTextKeyGesture);
        SelectNextItemKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(SelectNextItemKeyGesture), SelectNextItemKeyGesture);
        SelectPreviousItemKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(SelectPreviousItemKeyGesture), SelectPreviousItemKeyGesture);
        ConfirmItemSelectionKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(ConfirmItemSelectionKeyGesture), ConfirmItemSelectionKeyGesture);
        ClickMiningButtonKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(ClickMiningButtonKeyGesture), ClickMiningButtonKeyGesture);
        CaptureTextFromClipboardKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(CaptureTextFromClipboardKeyGesture), CaptureTextFromClipboardKeyGesture);
        CaptureTextFromWebSocketKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(CaptureTextFromWebSocketKeyGesture), CaptureTextFromWebSocketKeyGesture);
        CaptureTextFromTsukikageWebSocketKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(CaptureTextFromTsukikageWebSocketKeyGesture), CaptureTextFromTsukikageWebSocketKeyGesture);
        ReconnectToWebSocketServerKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(ReconnectToWebSocketServerKeyGesture), ReconnectToWebSocketServerKeyGesture);
        ReconnectToTsukikageWebSocketKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(ReconnectToTsukikageWebSocketKeyGesture), ReconnectToTsukikageWebSocketKeyGesture);
        DeleteCurrentLineKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(DeleteCurrentLineKeyGesture), DeleteCurrentLineKeyGesture);

        ShowPreferencesWindowKeyGesture =
            KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(ShowPreferencesWindowKeyGesture), ShowPreferencesWindowKeyGesture);
        ShowAddNameWindowKeyGesture =
            KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(ShowAddNameWindowKeyGesture), ShowAddNameWindowKeyGesture);
        ShowAddWordWindowKeyGesture =
            KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(ShowAddWordWindowKeyGesture), ShowAddWordWindowKeyGesture);
        SearchWithBrowserKeyGesture =
            KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(SearchWithBrowserKeyGesture), SearchWithBrowserKeyGesture);
        SearchWithAnkiConnectKeyGesture =
            KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(SearchWithAnkiConnectKeyGesture), SearchWithAnkiConnectKeyGesture);
        MousePassThroughModeKeyGesture =
            KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(MousePassThroughModeKeyGesture), MousePassThroughModeKeyGesture);
        SteppedBacklogBackwardsKeyGesture =
            KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(SteppedBacklogBackwardsKeyGesture), SteppedBacklogBackwardsKeyGesture);
        SteppedBacklogForwardsKeyGesture =
            KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(SteppedBacklogForwardsKeyGesture), SteppedBacklogForwardsKeyGesture);
        InactiveLookupModeKeyGesture =
            KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(InactiveLookupModeKeyGesture), InactiveLookupModeKeyGesture);
        MotivationKeyGesture =
            KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(MotivationKeyGesture), MotivationKeyGesture);

        ShowManageDictionariesWindowKeyGesture =
            KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(ShowManageDictionariesWindowKeyGesture),
                ShowManageDictionariesWindowKeyGesture);

        ShowManageFrequenciesWindowKeyGesture =
            KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(ShowManageFrequenciesWindowKeyGesture),
                ShowManageFrequenciesWindowKeyGesture);

        ShowManageAudioSourcesWindowKeyGesture =
            KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(ShowManageAudioSourcesWindowKeyGesture),
                ShowManageAudioSourcesWindowKeyGesture);

        ToggleMinimizedStateKeyGesture =
            KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(ToggleMinimizedStateKeyGesture),
                ToggleMinimizedStateKeyGesture);

        SelectedTextToSpeechKeyGesture = KeyGestureUtils.GetKeyGestureFromConfig(connection, configs, nameof(SelectedTextToSpeechKeyGesture), SelectedTextToSpeechKeyGesture);

        if (GlobalHotKeys && !DisableHotkeys)
        {
            WinApi.RegisterAllGlobalHotKeys(MainWindow.Instance.WindowHandle);
        }

        string addNameInputGestureText = ShowAddNameWindowKeyGesture.ToInputGestureText();
        string addWordInputGestureText = ShowAddWordWindowKeyGesture.ToInputGestureText();
        string searchInputGestureText = SearchWithBrowserKeyGesture.ToInputGestureText();
        string ankiSearchInputGestureText = SearchWithAnkiConnectKeyGesture.ToInputGestureText();

        MainWindow.Instance.AddNameMenuItem.InputGestureText = addNameInputGestureText;
        MainWindow.Instance.AddWordMenuItem.InputGestureText = addWordInputGestureText;
        MainWindow.Instance.SearchMenuItem.InputGestureText = searchInputGestureText;
        MainWindow.Instance.AnkiSearchMenuItem.InputGestureText = ankiSearchInputGestureText;

        MainWindow.Instance.AnkiSearchMenuItem.Visibility = coreConfigManager.AnkiIntegration
            ? Visibility.Visible
            : Visibility.Collapsed;

        Visibility llmVisibility = LLMIntegration ? Visibility.Visible : Visibility.Collapsed;
        MainWindow.Instance.ExplainUsageMenuItem.Visibility = llmVisibility;
        MainWindow.Instance.OpenLLMChatsMenuItem.Visibility = llmVisibility;
        if (!LLMIntegration)
        {
            LLMWindow.CloseIfOpen();
        }

        MainWindow.Instance.PreferencesMenuItem.SetInputGestureText(ShowPreferencesWindowKeyGesture);
        MainWindow.Instance.ManageDictionariesMenuItem.SetInputGestureText(ShowManageDictionariesWindowKeyGesture);
        MainWindow.Instance.ManageFrequenciesMenuItem.SetInputGestureText(ShowManageFrequenciesWindowKeyGesture);
        MainWindow.Instance.ManageAudioSourcesMenuItem.SetInputGestureText(ShowManageAudioSourcesWindowKeyGesture);
        MainWindow.Instance.StatsMenuItem.SetInputGestureText(ShowStatsKeyGesture);
        MainWindow.Instance.EnableEditingMenuItem.SetInputGestureText(TextBoxIsReadOnlyKeyGesture);

        {
            string? searchUrlStr = configs.GetValueOrDefault(nameof(SearchUrl));
            if (searchUrlStr is null)
            {
                ConfigDBManager.InsertSetting(connection, nameof(SearchUrl), SearchUrl);
            }
            else
            {
                searchUrlStr = searchUrlStr
                    .Replace(NetworkUtils.AllIpAddressToReplace, NetworkUtils.NormalizedLocalhostString, StringComparison.Ordinal)
                    .Replace(NetworkUtils.LocalhostStringToReplace, NetworkUtils.NormalizedLocalhostString, StringComparison.OrdinalIgnoreCase);

                if (Uri.IsWellFormedUriString(searchUrlStr.Replace("{SearchTerm}", "", StringComparison.OrdinalIgnoreCase), UriKind.Absolute))
                {
                    SearchUrl = searchUrlStr;
                }
                else
                {
                    ConfigDBManager.UpdateSetting(connection, nameof(SearchUrl), SearchUrl);
                    LoggerManager.Logger.Warning("Couldn't save Search URL, invalid URL");
                    NotificationManager.Notify(NotificationLevel.Error, "Couldn't save Search URL, invalid URL");
                }
            }
        }

        {
            string? browserPathStr = configs.GetValueOrDefault(nameof(BrowserPath));
            if (browserPathStr is null)
            {
                ConfigDBManager.InsertSetting(connection, nameof(BrowserPath), BrowserPath);
            }
            else if (!string.IsNullOrEmpty(browserPathStr) && !Path.IsPathFullyQualified(browserPathStr))
            {
                ConfigDBManager.UpdateSetting(connection, nameof(BrowserPath), BrowserPath);
                LoggerManager.Logger.Warning("Couldn't save Browser Path, invalid path");
                NotificationManager.Notify(NotificationLevel.Error, "Couldn't save Browser Path, invalid path");
            }
            else
            {
                BrowserPath = browserPathStr;
            }
        }

        {
            string mainWindowFontStr = ConfigDBManager.GetValueFromConfig(connection, configs, "Meiryo", MainWindowFontSettingName);
            FontFamily mainWindowFont = MainWindow.Instance.MainTextBox.FontFamily;
            MainWindow.Instance.MainTextBox.FontFamily = mainWindowFont.Source == mainWindowFontStr
                ? mainWindowFont
                : new FontFamily(mainWindowFontStr);

            string mainWindowFontWeightStr = ConfigDBManager.GetValueFromConfig(connection, configs, "Normal", MainWindowFontWeightSettingName);
            MainWindow.Instance.MainTextBox.FontWeight = WindowsUtils.GetFontWeightFromName(mainWindowFontWeightStr);
        }

        {
            string popupPositionRelativeToCursorStr = ConfigDBManager.GetValueFromConfig(connection, configs, BottomRight, PopupPositionRelativeToCursorSettingName);
            switch (popupPositionRelativeToCursorStr)
            {
                case TopLeft:
                    PositionPopupAboveCursor = true;
                    PositionPopupLeftOfCursor = true;
                    break;

                case TopRight:
                    PositionPopupAboveCursor = true;
                    PositionPopupLeftOfCursor = false;
                    break;

                case BottomLeft:
                    PositionPopupAboveCursor = false;
                    PositionPopupLeftOfCursor = true;
                    break;

                case BottomRight:
                    PositionPopupAboveCursor = false;
                    PositionPopupLeftOfCursor = false;
                    break;

                default:
                    ConfigDBManager.UpdateSetting(connection, PopupPositionRelativeToCursorSettingName, "BottomRight");
                    LoggerManager.Logger.Error("Invalid {TypeName} ({ClassName}.{MethodName}): {Value}", PopupPositionRelativeToCursorSettingName, nameof(ConfigManager), nameof(ApplyPreferences), popupPositionRelativeToCursorStr);
                    break;
            }
        }

        {
            string popupPositionRelativeToCursorForVerticalTextStr = ConfigDBManager.GetValueFromConfig(connection, configs, BottomLeft, PopupPositionRelativeToCursorForVerticalTextSettingName);
            switch (popupPositionRelativeToCursorForVerticalTextStr)
            {
                case TopLeft:
                    PositionPopupAboveCursorForVerticalText = true;
                    PositionPopupLeftOfCursorForVerticalText = true;
                    break;

                case TopRight:
                    PositionPopupAboveCursorForVerticalText = true;
                    PositionPopupLeftOfCursorForVerticalText = false;
                    break;

                case BottomLeft:
                    PositionPopupAboveCursorForVerticalText = false;
                    PositionPopupLeftOfCursorForVerticalText = true;
                    break;

                case BottomRight:
                    PositionPopupAboveCursorForVerticalText = false;
                    PositionPopupLeftOfCursorForVerticalText = false;
                    break;

                default:
                    ConfigDBManager.UpdateSetting(connection, PopupPositionRelativeToCursorForVerticalTextSettingName, BottomLeft);
                    LoggerManager.Logger.Error("Invalid {TypeName} ({ClassName}.{MethodName}): {Value}", PopupPositionRelativeToCursorForVerticalTextSettingName, nameof(ConfigManager), nameof(ApplyPreferences), popupPositionRelativeToCursorForVerticalTextStr);
                    break;
            }
        }

        {
            string popupFlipStr = ConfigDBManager.GetValueFromConfig(connection, configs, "Both", PopupFlipSettingName);
            switch (popupFlipStr)
            {
                case "X":
                    PopupFlipX = true;
                    PopupFlipY = false;
                    break;

                case "Y":
                    PopupFlipX = false;
                    PopupFlipY = true;
                    break;

                case "Both":
                    PopupFlipX = true;
                    PopupFlipY = true;
                    break;

                default:
                    ConfigDBManager.UpdateSetting(connection, PopupFlipSettingName, "Both");
                    LoggerManager.Logger.Error("Invalid {TypeName} ({ClassName}.{MethodName}): {Value}", PopupFlipSettingName, nameof(ConfigManager), nameof(ApplyPreferences), popupFlipStr);
                    break;
            }
        }

        {
            string popupFlipForVerticalTextStr = ConfigDBManager.GetValueFromConfig(connection, configs, "Both", PopupFlipForVerticalTextSettingName);
            switch (popupFlipForVerticalTextStr)
            {
                case "X":
                    PopupFlipXForVerticalText = true;
                    PopupFlipYForVerticalText = false;
                    break;

                case "Y":
                    PopupFlipXForVerticalText = false;
                    PopupFlipYForVerticalText = true;
                    break;

                case "Both":
                    PopupFlipXForVerticalText = true;
                    PopupFlipYForVerticalText = true;
                    break;

                default:
                    ConfigDBManager.UpdateSetting(connection, PopupFlipForVerticalTextSettingName, "Both");
                    LoggerManager.Logger.Error("Invalid {TypeName} ({ClassName}.{MethodName}): {Value}", PopupFlipForVerticalTextSettingName, nameof(ConfigManager), nameof(ApplyPreferences), popupFlipForVerticalTextStr);
                    break;
            }
        }

        {
            string lookupModeStr = ConfigDBManager.GetValueFromConfig(connection, configs, "Hover", LookupModeSettingName);
            switch (lookupModeStr)
            {
                case "Hover":
                    LookupOnMouseClickOnly = false;
                    LookupOnSelectOnly = false;
                    break;

                case "Click":
                    LookupOnMouseClickOnly = true;
                    LookupOnSelectOnly = false;
                    break;

                case "Select":
                    LookupOnMouseClickOnly = false;
                    LookupOnSelectOnly = true;
                    break;

                default:
                    LookupOnMouseClickOnly = false;
                    LookupOnSelectOnly = false;
                    break;
            }
        }

        {
            string popupFontStr = ConfigDBManager.GetValueFromConfig(connection, configs, PopupFont.Source, nameof(PopupFont));
            if (PopupFont.Source != popupFontStr)
            {
                PopupFont = new FontFamily(popupFontStr);
            }

            // Check the cached measurement font separately because resetting preferences replaces ConfigManager without resetting this cache.
            if (WindowsUtils.PopupFontTypeFace.FontFamily.Source != popupFontStr)
            {
                WindowsUtils.PopupFontTypeFace = new Typeface(popupFontStr);
                WindowsUtils.PopupGlyphTypeface = WindowsUtils.PopupFontTypeFace.TryGetGlyphTypeface(out GlyphTypeface? glyphTypeface) ? glyphTypeface : null;
            }
        }

        PopupWindow? currentPopupWindow = MainWindow.Instance.FirstPopupWindow;
        string toggleDictTabsInputGestureText = ToggleVisibilityOfDictionaryTabsInMiningModeKeyGesture.ToInputGestureText();
        string closePopupInputGestureText = ClosePopupKeyGesture.ToInputGestureText();

        while (currentPopupWindow is not null)
        {
            currentPopupWindow.Background = PopupBackgroundColor;
            currentPopupWindow.Foreground = DefinitionsColor;
            currentPopupWindow.FontFamily = PopupFont;

            currentPopupWindow.AllDictionaryTabButton.FontSize = PopupDictionaryTabFontSize;

            currentPopupWindow.SetSizeToContent(PopupDynamicWidth, PopupDynamicHeight, PopupMaxWidth, PopupMaxHeight, PopupMinWidth, PopupMinHeight);

            currentPopupWindow.AddNameMenuItem.InputGestureText = addNameInputGestureText;
            currentPopupWindow.AddWordMenuItem.InputGestureText = addWordInputGestureText;
            currentPopupWindow.SearchMenuItem.InputGestureText = searchInputGestureText;
            currentPopupWindow.AnkiSearchMenuItem.InputGestureText = ankiSearchInputGestureText;

            currentPopupWindow.AnkiSearchMenuItem.Visibility = coreConfigManager.AnkiIntegration
                ? Visibility.Visible
                : Visibility.Collapsed;

            currentPopupWindow.TitleBarToggleVisibilityOfDictTabsMenuItem.InputGestureText = toggleDictTabsInputGestureText;
            currentPopupWindow.TitleBarHidePopupMenuItem.InputGestureText = closePopupInputGestureText;

            currentPopupWindow.DictTabButtonsItemsControlToggleVisibilityOfDictTabsMenuItem.InputGestureText = toggleDictTabsInputGestureText;
            currentPopupWindow.DictTabButtonsItemsControlHidePopupMenuItem.InputGestureText = closePopupInputGestureText;

            if (!HideDictTabsWithNoResults)
            {
                currentPopupWindow.MakeDictTypeButtonsVisible();
            }

            currentPopupWindow = PopupWindowUtils.PopupWindows[currentPopupWindow.PopupIndex + 1];
        }

        transaction.Commit();
    }

    public void LoadPreferenceWindow(PreferencesWindow preferenceWindow)
    {
        preferenceWindow.JLVersionTextBlock.Text = string.Create(CultureInfo.InvariantCulture, $"v{WindowsUtils.JLVersion}");
        preferenceWindow.DisableHotkeysKeyGestureTextBox.Text = DisableHotkeysKeyGesture.ToFormattedString();
        preferenceWindow.MiningModeKeyGestureTextBox.Text = MiningModeKeyGesture.ToFormattedString();
        preferenceWindow.PlayAudioKeyGestureTextBox.Text = PlayAudioKeyGesture.ToFormattedString();
        preferenceWindow.KanjiModeKeyGestureTextBox.Text = KanjiModeKeyGesture.ToFormattedString();
        preferenceWindow.NameModeKeyGestureTextBox.Text = NameModeKeyGesture.ToFormattedString();
        preferenceWindow.WordModeKeyGestureTextBox.Text = WordModeKeyGesture.ToFormattedString();
        preferenceWindow.OtherModeKeyGestureTextBox.Text = OtherModeKeyGesture.ToFormattedString();
        preferenceWindow.AllModeKeyGestureTextBox.Text = AllModeKeyGesture.ToFormattedString();
        preferenceWindow.ClickAudioButtonKeyGestureTextBox.Text = ClickAudioButtonKeyGesture.ToFormattedString();
        preferenceWindow.LookupKeyKeyGestureTextBox.Text = LookupKeyKeyGesture.ToFormattedString();

        preferenceWindow.ShowManageDictionariesWindowKeyGestureTextBox.Text =
            ShowManageDictionariesWindowKeyGesture.ToFormattedString();
        preferenceWindow.ShowManageFrequenciesWindowKeyGestureTextBox.Text =
            ShowManageFrequenciesWindowKeyGesture.ToFormattedString();
        preferenceWindow.ShowManageAudioSourcesWindowKeyGestureTextBox.Text =
            ShowManageAudioSourcesWindowKeyGesture.ToFormattedString();
        preferenceWindow.ShowPreferencesWindowKeyGestureTextBox.Text =
            ShowPreferencesWindowKeyGesture.ToFormattedString();
        preferenceWindow.ShowAddNameWindowKeyGestureTextBox.Text =
            ShowAddNameWindowKeyGesture.ToFormattedString();
        preferenceWindow.ShowAddWordWindowKeyGestureTextBox.Text =
            ShowAddWordWindowKeyGesture.ToFormattedString();
        preferenceWindow.SearchWithBrowserKeyGestureTextBox.Text =
            SearchWithBrowserKeyGesture.ToFormattedString();
        preferenceWindow.SearchWithAnkiConnectKeyGestureTextBox.Text =
            SearchWithAnkiConnectKeyGesture.ToFormattedString();
        preferenceWindow.MousePassThroughModeKeyGestureTextBox.Text =
            MousePassThroughModeKeyGesture.ToFormattedString();
        preferenceWindow.SteppedBacklogBackwardsKeyGestureTextBox.Text =
            SteppedBacklogBackwardsKeyGesture.ToFormattedString();
        preferenceWindow.SteppedBacklogForwardsKeyGestureTextBox.Text =
            SteppedBacklogForwardsKeyGesture.ToFormattedString();
        preferenceWindow.InactiveLookupModeKeyGestureTextBox.Text =
            InactiveLookupModeKeyGesture.ToFormattedString();
        preferenceWindow.MotivationKeyGestureTextBox.Text =
            MotivationKeyGesture.ToFormattedString();
        preferenceWindow.ClosePopupKeyGestureTextBox.Text =
            ClosePopupKeyGesture.ToFormattedString();
        preferenceWindow.ShowStatsKeyGestureTextBox.Text =
            ShowStatsKeyGesture.ToFormattedString();
        preferenceWindow.NextDictKeyGestureTextBox.Text =
            NextDictKeyGesture.ToFormattedString();
        preferenceWindow.PreviousDictKeyGestureTextBox.Text =
            PreviousDictKeyGesture.ToFormattedString();
        preferenceWindow.ToggleVisibilityOfDictionaryTabsInMiningModeKeyGestureTextBox.Text =
            ToggleVisibilityOfDictionaryTabsInMiningModeKeyGesture.ToFormattedString();
        preferenceWindow.ScrollUpKeyGestureTextBox.Text =
            ScrollUpKeyGesture.ToFormattedString();
        preferenceWindow.ScrollDownKeyGestureTextBox.Text =
            ScrollDownKeyGesture.ToFormattedString();
        preferenceWindow.MakeMainWindowOpaqueKeyGestureTextBox.Text =
            MakeMainWindowOpaqueKeyGesture.ToFormattedString();
        preferenceWindow.BringMainWindowToTopKeyGestureTextBox.Text =
            BringMainWindowToTopKeyGesture.ToFormattedString();
        preferenceWindow.ToggleTextOnlyVisibleOnHoverKeyGestureTextBox.Text =
            ToggleTextOnlyVisibleOnHoverKeyGesture.ToFormattedString();
        preferenceWindow.OpenLastCreatedNoteInAnkiKeygestureTextBox.Text =
            OpenLastCreatedNoteInAnkiKeyGesture.ToFormattedString();
        preferenceWindow.AlwaysOnTopKeyGestureTextBox.Text =
            AlwaysOnTopKeyGesture.ToFormattedString();
        preferenceWindow.TextBoxIsReadOnlyKeyGestureTextBox.Text =
            TextBoxIsReadOnlyKeyGesture.ToFormattedString();
        preferenceWindow.ToggleAlwaysShowMainTextBoxCaretKeyGestureTextBox.Text =
            ToggleAlwaysShowMainTextBoxCaretKeyGesture.ToFormattedString();
        preferenceWindow.MoveCaretLeftKeyGestureTextBox.Text =
            MoveCaretLeftKeyGesture.ToFormattedString();
        preferenceWindow.MoveCaretRightKeyGestureTextBox.Text =
            MoveCaretRightKeyGesture.ToFormattedString();
        preferenceWindow.MoveCaretUpKeyGestureTextBox.Text =
            MoveCaretUpKeyGesture.ToFormattedString();
        preferenceWindow.MoveCaretDownKeyGestureTextBox.Text =
            MoveCaretDownKeyGesture.ToFormattedString();
        preferenceWindow.LookupTermAtCaretIndexKeyGestureTextBox.Text =
            LookupTermAtCaretIndexKeyGesture.ToFormattedString();
        preferenceWindow.LookupFirstTermKeyGestureTextBox.Text =
            LookupFirstTermKeyGesture.ToFormattedString();
        preferenceWindow.LookupSelectedTextKeyGestureTextBox.Text =
            LookupSelectedTextKeyGesture.ToFormattedString();
        preferenceWindow.SelectNextItemKeyGestureTextBox.Text =
            SelectNextItemKeyGesture.ToFormattedString();
        preferenceWindow.SelectPreviousItemKeyGestureTextBox.Text =
            SelectPreviousItemKeyGesture.ToFormattedString();
        preferenceWindow.ConfirmItemSelectionKeyGestureTextBox.Text =
            ConfirmItemSelectionKeyGesture.ToFormattedString();
        preferenceWindow.ClickMiningButtonKeyGestureTextBox.Text =
            ClickMiningButtonKeyGesture.ToFormattedString();
        preferenceWindow.CaptureTextFromClipboardKeyGestureTextBox.Text =
            CaptureTextFromClipboardKeyGesture.ToFormattedString();
        preferenceWindow.CaptureTextFromWebSocketKeyGestureTextBox.Text =
            CaptureTextFromWebSocketKeyGesture.ToFormattedString();
        preferenceWindow.CaptureTextFromTsukikageWebSocketKeyGestureTextBox.Text =
            CaptureTextFromTsukikageWebSocketKeyGesture.ToFormattedString();
        preferenceWindow.ReconnectToWebSocketServerKeyGestureTextBox.Text =
            ReconnectToWebSocketServerKeyGesture.ToFormattedString();
        preferenceWindow.ReconnectToTsukikageWebSocketKeyGestureTextBox.Text =
            ReconnectToTsukikageWebSocketKeyGesture.ToFormattedString();
        preferenceWindow.DeleteCurrentLineKeyGestureTextBox.Text =
            DeleteCurrentLineKeyGesture.ToFormattedString();
        preferenceWindow.ToggleMinimizedStateKeyGestureTextBox.Text =
            ToggleMinimizedStateKeyGesture.ToFormattedString();
        preferenceWindow.SelectedTextToSpeechTextBox.Text =
            SelectedTextToSpeechKeyGesture.ToFormattedString();

        WindowsUtils.SetButtonColor(preferenceWindow.HighlightColorButton, HighlightColor);
        WindowsUtils.SetButtonColor(preferenceWindow.MainWindowBackgroundColorButton, MainWindow.Instance.Background.CloneCurrentValue());
        WindowsUtils.SetButtonColor(preferenceWindow.TextBoxTextColorButton, MainWindowTextColor);
        WindowsUtils.SetButtonColor(preferenceWindow.TextBoxBacklogTextColorButton, MainWindowBacklogTextColor);
        WindowsUtils.SetButtonColor(preferenceWindow.MainTextBoxDropShadowEffectColorButton, MainTextBoxDropShadowEffectColor);
        WindowsUtils.SetButtonColor(preferenceWindow.DeconjugationInfoColorButton, DeconjugationInfoColor);
        WindowsUtils.SetButtonColor(preferenceWindow.DefinitionsColorButton, DefinitionsColor);
        WindowsUtils.SetButtonColor(preferenceWindow.FrequencyColorButton, FrequencyColor);
        WindowsUtils.SetButtonColor(preferenceWindow.PrimarySpellingColorButton, PrimarySpellingColor);
        WindowsUtils.SetButtonColor(preferenceWindow.ReadingsColorButton, ReadingsColor);
        WindowsUtils.SetButtonColor(preferenceWindow.AlternativeSpellingsColorButton, AlternativeSpellingsColor);
        WindowsUtils.SetButtonColor(preferenceWindow.PopupBackgroundColorButton, PopupBackgroundColor);
        WindowsUtils.SetButtonColor(preferenceWindow.SeparatorColorButton, SeparatorColor);
        WindowsUtils.SetButtonColor(preferenceWindow.DictTypeColorButton, DictTypeColor);
        WindowsUtils.SetButtonColor(preferenceWindow.AudioButtonColorButton, AudioButtonColor);
        WindowsUtils.SetButtonColor(preferenceWindow.MiningButtonColorButton, MiningButtonColor);

        CoreConfigManager coreConfigManager = CoreConfigManager.Instance;
        preferenceWindow.SearchUrlTextBox.Text = SearchUrl;
        preferenceWindow.BrowserPathTextBox.Text = BrowserPath;
        preferenceWindow.MpvNamedPipePathTextBox.Text = coreConfigManager.MpvNamedPipePath;
        preferenceWindow.AnkiConnectApiKeyTextBox.Text = coreConfigManager.AnkiConnectApiKey;
        preferenceWindow.LLMIntegrationCheckBox.IsChecked = LLMIntegration;
        preferenceWindow.LLMAddressTextBox.Text = LLMAddress;
        preferenceWindow.LLMModelTextBox.Text = LLMModel;
        preferenceWindow.LLMDefaultThinkingLevelComboBox.ItemsSource = Enum.GetValues<LLMThinkingLevel>();
        preferenceWindow.LLMDefaultThinkingLevelComboBox.SelectedItem = LLMDefaultThinkingLevel;
        preferenceWindow.LLMApiKeyBox.Password = LLMApiKey;
        preferenceWindow.LLMExplainPromptTextBox.Text = LLMExplainPrompt;
        preferenceWindow.LLMValidationTextBlock.Text = "";
        preferenceWindow.MaxSearchLengthNumericUpDown.Value = MaxSearchLength;
        preferenceWindow.MainWindowLookupDelayNumericUpDown.Value = MainWindowLookupDelay;
        preferenceWindow.PopupLookupDelayNumericUpDown.Value = PopupLookupDelay;
        preferenceWindow.AnkiUriTextBox.Text = coreConfigManager.AnkiConnectUri.OriginalString;
        preferenceWindow.WebSocketUrisTextBox.Text = string.Join('\n', coreConfigManager.WebSocketUris.Select(static ws => ws.OriginalString));
        preferenceWindow.TsukikageWebSocketUriTextBox.Text = coreConfigManager.TsukikageWebSocketUri.OriginalString;
        preferenceWindow.ForceSyncAnkiCheckBox.IsChecked = coreConfigManager.ForceSyncAnki;
        preferenceWindow.NotifyWhenMiningSucceedsCheckBox.IsChecked = coreConfigManager.NotifyWhenMiningSucceeds;
        preferenceWindow.AllowDuplicateCardsCheckBox.IsChecked = coreConfigManager.AllowDuplicateCards;
        preferenceWindow.CheckChildDecksForDuplicatesCheckBox.IsChecked = coreConfigManager.CheckChildDecksForDuplicates;
        preferenceWindow.CheckAllNoteTypesForDuplicatesCheckBox.IsChecked = coreConfigManager.CheckAllNoteTypesForDuplicates;
        preferenceWindow.CheckEntireCollectionForDuplicatesCheckBox.IsChecked = coreConfigManager.CheckEntireCollectionForDuplicates;
        preferenceWindow.CheckForDuplicateCardsCheckBox.IsChecked = coreConfigManager.CheckForDuplicateCards;
        preferenceWindow.DuplicateCheckIndependentOfMiningModeCheckBox.IsChecked = coreConfigManager.DuplicateCheckIndependentOfMiningMode;
        preferenceWindow.AutoAdjustFontSizesOnResolutionChangeCheckBox.IsChecked = AutoAdjustFontSizesOnResolutionChange;
        preferenceWindow.EnableMiningModeForDelayedLookupsCheckBox.IsChecked = EnableMiningModeForDelayedLookups;
        preferenceWindow.HighlightLongestMatchCheckBox.IsChecked = HighlightLongestMatch;
        preferenceWindow.AutoPlayAudioCheckBox.IsChecked = AutoPlayAudio;
        preferenceWindow.CheckForJLUpdatesOnStartUpCheckBox.IsChecked = coreConfigManager.CheckForJLUpdatesOnStartUp;
        preferenceWindow.TrackTermLookupCountsCheckBox.IsChecked = coreConfigManager.TrackTermLookupCounts;
        preferenceWindow.GlobalHotKeysCheckBox.IsChecked = GlobalHotKeys;
        preferenceWindow.StopIncreasingTimeAndCharStatsWhenMinimizedCheckBox.IsChecked = StopIncreasingTimeAndCharStatsWhenMinimized;
        preferenceWindow.StripPunctuationBeforeCalculatingCharacterCountCheckBox.IsChecked = StripPunctuationBeforeCalculatingCharacterCount;
        preferenceWindow.MineToFileInsteadOfAnkiCheckBox.IsChecked = MineToFileInsteadOfAnki;
        preferenceWindow.AlwaysOnTopCheckBox.IsChecked = AlwaysOnTop;
        preferenceWindow.RequireLookupKeyPressCheckBox.IsChecked = RequireLookupKeyPress;
        preferenceWindow.DisableHotkeysCheckBox.IsChecked = DisableHotkeys;
        preferenceWindow.FocusableCheckBox.IsChecked = Focusable;
        preferenceWindow.RestoreFocusToPreviouslyActiveWindowCheckBox.IsChecked = RestoreFocusToPreviouslyActiveWindow;
        preferenceWindow.TextOnlyVisibleOnHoverCheckBox.IsChecked = TextOnlyVisibleOnHover;
        preferenceWindow.BlurTextOnUnhoverCheckBox.IsChecked = BlurTextOnUnhover;
        preferenceWindow.AutoPauseOrResumeMpvOnHoverChangeCheckBox.IsChecked = AutoPauseOrResumeMpvOnHoverChange;
        preferenceWindow.AnkiIntegrationCheckBox.IsChecked = coreConfigManager.AnkiIntegration;
        preferenceWindow.AutoShowAnkiNoteAfterMiningCheckBox.IsChecked = coreConfigManager.AutoShowAnkiNoteAfterMining;

        preferenceWindow.MainWindowDynamicWidthCheckBox.IsChecked = MainWindowDynamicWidth;
        preferenceWindow.MainWindowDynamicHeightCheckBox.IsChecked = MainWindowDynamicHeight;

        preferenceWindow.MainWindowMaxDynamicWidthNumericUpDown.Value = MainWindowMaxDynamicWidth;
        preferenceWindow.MainWindowMaxDynamicHeightNumericUpDown.Value = MainWindowMaxDynamicHeight;
        preferenceWindow.MainWindowMinDynamicWidthNumericUpDown.Value = MainWindowMinDynamicWidth;
        preferenceWindow.MainWindowMinDynamicHeightNumericUpDown.Value = MainWindowMinDynamicHeight;

        preferenceWindow.MainWindowHeightNumericUpDown.Value = MainWindowHeight;
        preferenceWindow.MainWindowWidthNumericUpDown.Value = MainWindowWidth;
        preferenceWindow.TextBoxFontSizeNumericUpDown.Value = MainWindow.Instance.FontSizeSlider.Value;
        preferenceWindow.MainWindowOpacityNumericUpDown.Value = MainWindow.Instance.OpacitySlider.Value;

        preferenceWindow.ChangeMainWindowBackgroundOpacityOnUnhoverCheckBox.IsChecked = ChangeMainWindowBackgroundOpacityOnUnhover;
        preferenceWindow.MainWindowBackgroundOpacityOnUnhoverNumericUpDown.Value = MainWindowBackgroundOpacityOnUnhover;

        preferenceWindow.MainTextBoxDropShadowEffectDirectionNumericUpDown.Value = MainTextBoxDropShadowEffectDirection;
        preferenceWindow.MainTextBoxDropShadowEffectBlurRadiusNumericUpDown.Value = MainTextBoxDropShadowEffectBlurRadius;
        preferenceWindow.MainTextBoxDropShadowEffectShadowDepthNumericUpDown.Value = MainTextBoxDropShadowEffectShadowDepth;
        preferenceWindow.MainTextBoxDropShadowEffectBlurOpacityNumericUpDown.Value = MainTextBoxDropShadowEffectBlurOpacity;

        preferenceWindow.TextBoxIsReadOnlyCheckBox.IsChecked = TextBoxIsReadOnly;
        preferenceWindow.AlwaysShowMainTextBoxCaretCheckBox.IsChecked = AlwaysShowMainTextBoxCaret;
        preferenceWindow.TextBoxTrimWhiteSpaceCharactersCheckBox.IsChecked = coreConfigManager.TextBoxTrimWhiteSpaceCharacters;
        preferenceWindow.TextBoxRemoveNewlinesCheckBox.IsChecked = coreConfigManager.TextBoxRemoveNewlines;
        preferenceWindow.CaptureTextFromClipboardCheckBox.IsChecked = coreConfigManager.CaptureTextFromClipboard;
        preferenceWindow.CaptureTextFromWebSocketCheckBox.IsChecked = coreConfigManager.CaptureTextFromWebSocket;
        preferenceWindow.AutoReconnectToWebSocketCheckBox.IsChecked = coreConfigManager.AutoReconnectToWebSocket;
        preferenceWindow.CaptureTextFromTsukikageWebSocketCheckBox.IsChecked = coreConfigManager.CaptureTextFromTsukikageWebsocket;
        preferenceWindow.IgnoreHoveredTsukikageTextForStatsCheckBox.IsChecked = coreConfigManager.IgnoreHoveredTsukikageTextForStats;
        preferenceWindow.AutoReconnectToTsukikageWebSocketCheckBox.IsChecked = coreConfigManager.AutoReconnectToTsukikageWebSocket;
        preferenceWindow.OnlyCaptureTextWithJapaneseCharsCheckBox.IsChecked = OnlyCaptureTextWithJapaneseChars;
        preferenceWindow.DisableLookupsForNonJapaneseCharsInMainWindowCheckBox.IsChecked = DisableLookupsForNonJapaneseCharsInMainWindow;
        preferenceWindow.MainWindowFocusOnHoverCheckBox.IsChecked = MainWindowFocusOnHover;
        preferenceWindow.ShowMainWindowBorderOnFocusCheckBox.IsChecked = ShowMainWindowBorderOnFocus;
        preferenceWindow.SteppedBacklogWithMouseWheelCheckBox.IsChecked = SteppedBacklogWithMouseWheel;
        preferenceWindow.MaxBacklogCapacityNumericUpDown.Value = MaxBacklogCapacity;
        preferenceWindow.AlwaysShowBacklogCheckBox.IsChecked = AlwaysShowBacklog;
        preferenceWindow.AutoSaveBacklogBeforeClosingCheckBox.IsChecked = AutoSaveBacklogBeforeClosing;
        preferenceWindow.AutoSaveSessionStatsBeforeClosingCheckBox.IsChecked = AutoSaveSessionStatsBeforeClosing;
        preferenceWindow.SaveBacklogTimestampsCheckBox.IsChecked = SaveBacklogTimestamps;
        preferenceWindow.TextToSpeechOnTextChangeCheckBox.IsChecked = TextToSpeechOnTextChange;
        preferenceWindow.HidePopupsOnTextChangeCheckBox.IsChecked = HidePopupsOnTextChange;
        preferenceWindow.DiscardIdenticalTextCheckBox.IsChecked = DiscardIdenticalText;
        preferenceWindow.DiscardIdenticalTextAllBacklogCheckBox.IsChecked = DiscardIdenticalTextAllBacklog;
        preferenceWindow.MergeSequentialTextsWhenTheyMatchCheckBox.IsChecked = MergeSequentialTextsWhenTheyMatch;
        preferenceWindow.AllowPartialMatchingForTextMergeCheckBox.IsChecked = AllowPartialMatchingForTextMerge;
        preferenceWindow.TextBoxUseCustomLineHeightCheckBox.IsChecked = TextBoxUseCustomLineHeight;
        preferenceWindow.ToggleHideAllTitleBarButtonsWhenMouseIsNotOverTitleBarCheckBox.IsChecked = HideAllTitleBarButtonsWhenMouseIsNotOverTitleBar;
        preferenceWindow.HorizontallyCenterMainWindowTextCheckBox.IsChecked = HorizontallyCenterMainWindowText;

        // Cache font data; keep the controls and their collection views owned by this window.
        FontInfo[] fonts = s_japaneseFonts ??= WindowsUtils.FindJapaneseFonts();
        preferenceWindow.MainWindowFontComboBox.ItemsSource ??= new ListCollectionView(WindowsUtils.CreateFontComboBoxItems(fonts));
        preferenceWindow.MainWindowFontComboBox.SelectedIndex = Array.FindIndex(fonts, static font => font.FontFamily.Source == MainWindow.Instance.MainTextBox.FontFamily.Source);
        if (preferenceWindow.MainWindowFontComboBox.SelectedIndex < 0)
        {
            preferenceWindow.MainWindowFontComboBox.SelectedIndex = 0;
        }

        ComboBoxItem[] mainWindowFontWeights = preferenceWindow.MainWindowFontWeightComboBox.ItemsSource is ListCollectionView fontWeightView
            ? (ComboBoxItem[])fontWeightView.SourceCollection
            : [];
        if (mainWindowFontWeights.Length is 0)
        {
            string mainWindowFont = (string)preferenceWindow.MainWindowFontComboBox.SelectedValue;
            mainWindowFontWeights = WindowsUtils.GetFontWeightNames(mainWindowFont);
            preferenceWindow.MainWindowFontWeightComboBox.ItemsSource = new ListCollectionView(mainWindowFontWeights);
        }

        int mainWindowFontWeightIndex = Array.FindIndex(mainWindowFontWeights, static fw => (string)fw.Content == MainWindow.Instance.MainTextBox.FontWeight.ToString());
        if (mainWindowFontWeightIndex < 0)
        {
            mainWindowFontWeightIndex = Array.FindIndex(mainWindowFontWeights, static fw => fw.Content is "Normal");
            if (mainWindowFontWeightIndex < 0)
            {
                mainWindowFontWeightIndex = 0;
            }
        }

        preferenceWindow.MainWindowFontWeightComboBox.SelectedIndex = mainWindowFontWeightIndex;

        preferenceWindow.PopupFontComboBox.ItemsSource ??= new ListCollectionView(WindowsUtils.CreateFontComboBoxItems(fonts));
        preferenceWindow.PopupFontComboBox.SelectedIndex =
            Array.FindIndex(fonts, font => font.FontFamily.Source == PopupFont.Source);

        if (preferenceWindow.PopupFontComboBox.SelectedIndex < 0)
        {
            preferenceWindow.PopupFontComboBox.SelectedIndex = 0;
        }

        Rectangle bounds = WindowsUtils.ActiveScreen.Bounds;
        preferenceWindow.PopupMaxHeightNumericUpDown.Maximum = bounds.Height;
        preferenceWindow.PopupMaxWidthNumericUpDown.Maximum = bounds.Width;

        preferenceWindow.MaxNumResultsNotInMiningModeNumericUpDown.Value = MaxNumResultsNotInMiningMode;

        preferenceWindow.PopupMaxHeightNumericUpDown.Value = PopupMaxHeight;
        preferenceWindow.PopupMaxWidthNumericUpDown.Value = PopupMaxWidth;
        preferenceWindow.PopupMinHeightNumericUpDown.Value = PopupMinHeight;
        preferenceWindow.PopupMinWidthNumericUpDown.Value = PopupMinWidth;
        preferenceWindow.FixedPopupPositioningCheckBox.IsChecked = FixedPopupPositioning;
        preferenceWindow.FixedPopupRightPositioningCheckBox.IsChecked = FixedPopupRightPositioning;
        preferenceWindow.FixedPopupBottomPositioningCheckBox.IsChecked = FixedPopupBottomPositioning;
        preferenceWindow.FixedPopupXPositionNumericUpDown.Value = FixedPopupXPosition;
        preferenceWindow.FixedPopupYPositionNumericUpDown.Value = FixedPopupYPosition;
        preferenceWindow.PopupDynamicHeightCheckBox.IsChecked = PopupDynamicHeight;
        preferenceWindow.PopupDynamicWidthCheckBox.IsChecked = PopupDynamicWidth;
        preferenceWindow.RepositionMainWindowOnTextChangeByBottomPositionCheckBox.IsChecked = RepositionMainWindowOnTextChangeByBottomPosition;
        preferenceWindow.RepositionMainWindowOnTextChangeByRightPositionCheckBox.IsChecked = RepositionMainWindowOnTextChangeByRightPosition;

        preferenceWindow.AlternativeSpellingsFontSizeNumericUpDown.Value = AlternativeSpellingsFontSize;
        preferenceWindow.DeconjugationInfoFontSizeNumericUpDown.Value = DeconjugationInfoFontSize;
        preferenceWindow.DictTypeFontSizeNumericUpDown.Value = DictTypeFontSize;
        preferenceWindow.AudioButtonFontSizeNumericUpDown.Value = AudioButtonFontSize;
        preferenceWindow.MiningButtonFontSizeNumericUpDown.Value = MiningButtonFontSize;
        preferenceWindow.MaxDelayBetweenCopiesForMergingMatchingSequentialTextsInMillisecondsNumericUpDown.Value = MaxDelayBetweenCopiesForMergingMatchingSequentialTextsInMilliseconds;
        preferenceWindow.MaxTextLengthToCaptureNumericUpDown.Value = MaxTextLengthToCapture;

        preferenceWindow.TextBoxCustomLineHeightNumericUpDown.Value = TextBoxCustomLineHeight;
        preferenceWindow.PopupDictionaryTabFontSizeNumericUpDown.Value = PopupDictionaryTabFontSize;
        preferenceWindow.AutoHidePopupIfMouseIsNotOverItDelayInMillisecondsNumericUpDown.Value = AutoHidePopupIfMouseIsNotOverItDelayInMilliseconds;
        preferenceWindow.AutoEnableMiningModeForMouseMoveDelayInMillisecondsNumericUpDown.Value = AutoEnableMiningModeForMouseMoveDelayInMilliseconds;
        preferenceWindow.MinCharactersPerMinuteBeforeStoppingTimeTrackingNumericUpDown.Value = coreConfigManager.MinCharactersPerMinuteBeforeStoppingTimeTracking;
        preferenceWindow.DefinitionsFontSizeNumericUpDown.Value = DefinitionsFontSize;
        preferenceWindow.FrequencyFontSizeNumericUpDown.Value = FrequencyFontSize;
        preferenceWindow.PrimarySpellingFontSizeNumericUpDown.Value = PrimarySpellingFontSize;
        preferenceWindow.ReadingsFontSizeNumericUpDown.Value = ReadingsFontSize;
        preferenceWindow.PopupOpacityNumericUpDown.Value = PopupBackgroundColor.Opacity * 100;
        preferenceWindow.PopupFocusOnLookupCheckBox.IsChecked = PopupFocusOnLookup;
        preferenceWindow.PopupXOffsetNumericUpDown.Value = PopupXOffset;
        preferenceWindow.PopupYOffsetNumericUpDown.Value = PopupYOffset;
        preferenceWindow.PopupXOffsetForVerticalTextNumericUpDown.Value = PopupXOffsetForVerticalText;
        preferenceWindow.PopupYOffsetForVerticalTextNumericUpDown.Value = PopupYOffsetForVerticalText;
        preferenceWindow.MainWindowFixedRightPositionNumericUpDown.Value = MainWindowFixedRightPosition;
        preferenceWindow.MainWindowFixedBottomPositionNumericUpDown.Value = MainWindowFixedBottomPosition;

        preferenceWindow.LookupOnClickMouseButtonComboBox.SelectedValue = LookupOnClickMouseButton.ToString();
        preferenceWindow.MiningModeMouseButtonComboBox.SelectedValue = MiningModeMouseButton.ToString();
        preferenceWindow.MineMouseButtonComboBox.SelectedValue = MineMouseButton.ToString();
        preferenceWindow.MinePrimarySpellingMouseButtonComboBox.SelectedValue = MinePrimarySpellingMouseButton.ToString();

        preferenceWindow.DisableLookupsForNonJapaneseCharsInPopupsCheckBox.IsChecked = DisableLookupsForNonJapaneseCharsInPopups;
        preferenceWindow.HideDictTabsWithNoResultsCheckBox.IsChecked = HideDictTabsWithNoResults;
        preferenceWindow.AutoHidePopupIfMouseIsNotOverItCheckBox.IsChecked = AutoHidePopupIfMouseIsNotOverIt;
        preferenceWindow.AutoEnableMiningModeForMouseMoveCheckBox.IsChecked = AutoEnableMiningModeForMouseMove;

        preferenceWindow.AutoLookupFirstTermWhenTextIsCopiedFromClipboardCheckBox.IsChecked = AutoLookupFirstTermWhenTextIsCopiedFromClipboard;
        preferenceWindow.AutoLookupFirstTermWhenTextIsCopiedFromWebSocketCheckBox.IsChecked = AutoLookupFirstTermWhenTextIsCopiedFromWebSocket;
        preferenceWindow.AutoLookupFirstTermOnTextChangeOnlyWhenMainWindowIsMinimizedCheckBox.IsChecked = AutoLookupFirstTermOnTextChangeOnlyWhenMainWindowIsMinimized;
        preferenceWindow.ShowDictionaryTabsInMiningModeCheckBox.IsChecked = ShowDictionaryTabsInMiningMode;

        preferenceWindow.ThemeComboBox.SelectedValue = Theme;
        preferenceWindow.MainWindowTextVerticalAlignmentComboBox.SelectedValue = MainWindowTextVerticalAlignment;
        preferenceWindow.MainTextBoxEffectComboBox.SelectedValue = MainTextBoxEffect;

        using SqliteConnection? connection = ConfigDBManager.CreateReadOnlyDBConnection();
        Debug.Assert(connection is not null);
        preferenceWindow.ProfileComboBox.ItemsSource = ProfileDBUtils.GetProfileNames(connection);
        preferenceWindow.ProfileComboBox.SelectedItem = ProfileUtils.CurrentProfileName;

        Dictionary<string, string> settingValues = ConfigDBManager.GetSettingValues(connection, CoreConfigManager.MinimumLogLevelSettingName, PopupPositionRelativeToCursorSettingName, PopupPositionRelativeToCursorForVerticalTextSettingName, PopupFlipSettingName, PopupFlipForVerticalTextSettingName, LookupModeSettingName, nameof(CoreConfigManager.LookupCategory));
        preferenceWindow.MinimumLogLevelComboBox.SelectedValue = settingValues[CoreConfigManager.MinimumLogLevelSettingName];
        preferenceWindow.PopupPositionRelativeToCursorComboBox.SelectedValue = settingValues[PopupPositionRelativeToCursorSettingName];
        preferenceWindow.PopupPositionRelativeToCursorForVerticalTextComboBox.SelectedValue = settingValues[PopupPositionRelativeToCursorForVerticalTextSettingName];
        preferenceWindow.PopupFlipComboBox.SelectedValue = settingValues[PopupFlipSettingName];
        preferenceWindow.PopupFlipForVerticalTextComboBox.SelectedValue = settingValues[PopupFlipForVerticalTextSettingName];

        preferenceWindow.LookupModeComboBox.SelectedValue = settingValues[LookupModeSettingName];
        if (preferenceWindow.LookupModeComboBox.SelectedIndex < 0)
        {
            preferenceWindow.LookupModeComboBox.SelectedIndex = 0;
        }

        preferenceWindow.LookupCategoryComboBox.SelectedValue = settingValues[nameof(CoreConfigManager.LookupCategory)];
        if (preferenceWindow.LookupCategoryComboBox.SelectedIndex < 0)
        {
            preferenceWindow.LookupCategoryComboBox.SelectedIndex = 0;
        }
    }

    public async Task SavePreferences(PreferencesWindow preferenceWindow)
    {
        // ReSharper disable once UseAwaitUsing
        using SqliteConnection connection = ConfigDBManager.CreateReadWriteDBConnection();

#pragma warning disable CA1849 // Call async methods when in an async method
        // ReSharper disable once UseAwaitUsing
        using SqliteTransaction transaction = connection.BeginTransaction();
#pragma warning restore CA1849 // Call async methods when in an async method

        Dictionary<string, string> configs = ConfigDBManager.GetAllConfigs(connection);

        // ReSharper disable once UseAwaitUsing
        using SqliteCommand command = ConfigDBManager.CreateUpdateSettingCommand(connection);

        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(DisableHotkeysKeyGesture), preferenceWindow.DisableHotkeysKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(MiningModeKeyGesture), preferenceWindow.MiningModeKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(PlayAudioKeyGesture), preferenceWindow.PlayAudioKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(KanjiModeKeyGesture), preferenceWindow.KanjiModeKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(NameModeKeyGesture), preferenceWindow.NameModeKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(WordModeKeyGesture), preferenceWindow.WordModeKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(OtherModeKeyGesture), preferenceWindow.OtherModeKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(AllModeKeyGesture), preferenceWindow.AllModeKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(ClickAudioButtonKeyGesture), preferenceWindow.ClickAudioButtonKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(LookupKeyKeyGesture), preferenceWindow.LookupKeyKeyGestureTextBox.Text);

        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(ShowManageDictionariesWindowKeyGesture),
            preferenceWindow.ShowManageDictionariesWindowKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(ShowManageFrequenciesWindowKeyGesture),
            preferenceWindow.ShowManageFrequenciesWindowKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(ShowManageAudioSourcesWindowKeyGesture),
            preferenceWindow.ShowManageAudioSourcesWindowKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(ShowPreferencesWindowKeyGesture),
            preferenceWindow.ShowPreferencesWindowKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(ShowAddNameWindowKeyGesture),
            preferenceWindow.ShowAddNameWindowKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(ShowAddWordWindowKeyGesture),
            preferenceWindow.ShowAddWordWindowKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(SearchWithBrowserKeyGesture),
            preferenceWindow.SearchWithBrowserKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(SearchWithAnkiConnectKeyGesture),
            preferenceWindow.SearchWithAnkiConnectKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(MousePassThroughModeKeyGesture),
            preferenceWindow.MousePassThroughModeKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(SteppedBacklogBackwardsKeyGesture),
            preferenceWindow.SteppedBacklogBackwardsKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(SteppedBacklogForwardsKeyGesture),
            preferenceWindow.SteppedBacklogForwardsKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(InactiveLookupModeKeyGesture),
            preferenceWindow.InactiveLookupModeKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(MotivationKeyGesture),
            preferenceWindow.MotivationKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(ClosePopupKeyGesture),
            preferenceWindow.ClosePopupKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(ShowStatsKeyGesture),
            preferenceWindow.ShowStatsKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(NextDictKeyGesture),
            preferenceWindow.NextDictKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(PreviousDictKeyGesture),
            preferenceWindow.PreviousDictKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(ToggleVisibilityOfDictionaryTabsInMiningModeKeyGesture),
            preferenceWindow.ToggleVisibilityOfDictionaryTabsInMiningModeKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(ScrollUpKeyGesture),
            preferenceWindow.ScrollUpKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(ScrollDownKeyGesture),
            preferenceWindow.ScrollDownKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(MakeMainWindowOpaqueKeyGesture),
            preferenceWindow.MakeMainWindowOpaqueKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(BringMainWindowToTopKeyGesture),
            preferenceWindow.BringMainWindowToTopKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(ToggleTextOnlyVisibleOnHoverKeyGesture),
            preferenceWindow.ToggleTextOnlyVisibleOnHoverKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(OpenLastCreatedNoteInAnkiKeyGesture),
            preferenceWindow.OpenLastCreatedNoteInAnkiKeygestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(AlwaysOnTopKeyGesture),
            preferenceWindow.AlwaysOnTopKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(TextBoxIsReadOnlyKeyGesture),
            preferenceWindow.TextBoxIsReadOnlyKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(ToggleAlwaysShowMainTextBoxCaretKeyGesture),
            preferenceWindow.ToggleAlwaysShowMainTextBoxCaretKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(MoveCaretLeftKeyGesture),
            preferenceWindow.MoveCaretLeftKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(MoveCaretRightKeyGesture),
            preferenceWindow.MoveCaretRightKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(MoveCaretUpKeyGesture),
            preferenceWindow.MoveCaretUpKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(MoveCaretDownKeyGesture),
            preferenceWindow.MoveCaretDownKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(LookupTermAtCaretIndexKeyGesture),
            preferenceWindow.LookupTermAtCaretIndexKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(LookupFirstTermKeyGesture),
            preferenceWindow.LookupFirstTermKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(LookupSelectedTextKeyGesture),
            preferenceWindow.LookupSelectedTextKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(SelectNextItemKeyGesture),
            preferenceWindow.SelectNextItemKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(SelectPreviousItemKeyGesture),
            preferenceWindow.SelectPreviousItemKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(ConfirmItemSelectionKeyGesture),
            preferenceWindow.ConfirmItemSelectionKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(ClickMiningButtonKeyGesture),
            preferenceWindow.ClickMiningButtonKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(CaptureTextFromClipboardKeyGesture),
            preferenceWindow.CaptureTextFromClipboardKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(CaptureTextFromWebSocketKeyGesture),
            preferenceWindow.CaptureTextFromWebSocketKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(CaptureTextFromTsukikageWebSocketKeyGesture),
            preferenceWindow.CaptureTextFromTsukikageWebSocketKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(ReconnectToWebSocketServerKeyGesture),
            preferenceWindow.ReconnectToWebSocketServerKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(ReconnectToTsukikageWebSocketKeyGesture),
            preferenceWindow.ReconnectToTsukikageWebSocketKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(DeleteCurrentLineKeyGesture),
            preferenceWindow.DeleteCurrentLineKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(ToggleMinimizedStateKeyGesture),
            preferenceWindow.ToggleMinimizedStateKeyGestureTextBox.Text);
        KeyGestureUtils.UpdateKeyGesture(command, configs, nameof(SelectedTextToSpeechKeyGesture),
            preferenceWindow.SelectedTextToSpeechTextBox.Text);

        ConfigDBManager.UpdateSetting(command, configs, nameof(SearchUrl), preferenceWindow.SearchUrlTextBox.Text);
        ConfigDBManager.UpdateSetting(command, configs, nameof(BrowserPath), preferenceWindow.BrowserPathTextBox.Text);
        ConfigDBManager.UpdateSetting(command, configs, nameof(CoreConfigManager.MpvNamedPipePath), preferenceWindow.MpvNamedPipePathTextBox.Text);
        ConfigDBManager.UpdateSetting(command, configs, nameof(CoreConfigManager.AnkiConnectApiKey), preferenceWindow.AnkiConnectApiKeyTextBox.Text);
        bool llmIntegration = preferenceWindow.LLMIntegrationCheckBox.IsChecked is true;
        ConfigDBManager.UpdateSetting(command, configs, nameof(LLMIntegration), llmIntegration.ToString());
        if (llmIntegration)
        {
            ConfigDBManager.UpdateSetting(command, configs, nameof(LLMAddress), preferenceWindow.LLMAddressTextBox.Text.Trim());
            ConfigDBManager.UpdateSetting(command, configs, nameof(LLMModel), preferenceWindow.LLMModelTextBox.Text.Trim());
            LLMThinkingLevel thinkingLevel = preferenceWindow.LLMDefaultThinkingLevelComboBox.SelectedItem is LLMThinkingLevel level ? level : LLMClient.DefaultThinkingLevel;
            ConfigDBManager.UpdateSetting(command, configs, nameof(LLMDefaultThinkingLevel), thinkingLevel.ToString());
            ConfigDBManager.UpdateSetting(command, configs, nameof(LLMExplainPrompt), preferenceWindow.LLMExplainPromptTextBox.Text);
            string llmApiKey = preferenceWindow.LLMApiKeyBox.Password.Trim();
            if (llmApiKey != LLMApiKey)
            {
                ConfigDBManager.UpdateSetting(command, configs, nameof(LLMApiKey), ProtectApiKey(llmApiKey));
            }
        }

        ConfigDBManager.UpdateSetting(command, configs, nameof(MaxSearchLength), preferenceWindow.MaxSearchLengthNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, nameof(MainWindowLookupDelay), preferenceWindow.MainWindowLookupDelayNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));
        ConfigDBManager.UpdateSetting(command, configs, nameof(PopupLookupDelay), preferenceWindow.PopupLookupDelayNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, nameof(CoreConfigManager.AnkiConnectUri), preferenceWindow.AnkiUriTextBox.Text);
        ConfigDBManager.UpdateSetting(command, configs, nameof(CoreConfigManager.WebSocketUris), preferenceWindow.WebSocketUrisTextBox.Text);
        ConfigDBManager.UpdateSetting(command, configs, nameof(CoreConfigManager.TsukikageWebSocketUri), preferenceWindow.TsukikageWebSocketUriTextBox.Text);

        ConfigDBManager.UpdateSetting(command, configs, nameof(MainWindowDynamicWidth),
            preferenceWindow.MainWindowDynamicWidthCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(MainWindowDynamicHeight),
            preferenceWindow.MainWindowDynamicHeightCheckBox.IsChecked.ToString());

        double mainWindowMinDynamicWidth = preferenceWindow.MainWindowMinDynamicWidthNumericUpDown.Value;
        ConfigDBManager.UpdateSetting(command, configs, nameof(MainWindowMinDynamicWidth), mainWindowMinDynamicWidth.ToString(CultureInfo.InvariantCulture));
        double mainWindowMaxDynamicWidth = Math.Max(preferenceWindow.MainWindowMaxDynamicWidthNumericUpDown.Value, mainWindowMinDynamicWidth);
        ConfigDBManager.UpdateSetting(command, configs, nameof(MainWindowMaxDynamicWidth), mainWindowMaxDynamicWidth.ToString(CultureInfo.InvariantCulture));


        double mainWindowMinDynamicHeight = preferenceWindow.MainWindowMinDynamicHeightNumericUpDown.Value;
        ConfigDBManager.UpdateSetting(command, configs, nameof(MainWindowMinDynamicHeight), mainWindowMinDynamicHeight.ToString(CultureInfo.InvariantCulture));
        double mainWindowMaxDynamicHeight = Math.Max(preferenceWindow.MainWindowMaxDynamicHeightNumericUpDown.Value, mainWindowMinDynamicHeight);
        ConfigDBManager.UpdateSetting(command, configs, nameof(MainWindowMaxDynamicHeight), mainWindowMaxDynamicHeight.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, nameof(MainWindowWidth),
            preferenceWindow.MainWindowWidthNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, nameof(MainWindowHeight),
            preferenceWindow.MainWindowHeightNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, nameof(MainTextBoxDropShadowEffectDirection), preferenceWindow.MainTextBoxDropShadowEffectDirectionNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));
        ConfigDBManager.UpdateSetting(command, configs, nameof(MainTextBoxDropShadowEffectBlurRadius), preferenceWindow.MainTextBoxDropShadowEffectBlurRadiusNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));
        ConfigDBManager.UpdateSetting(command, configs, nameof(MainTextBoxDropShadowEffectShadowDepth), preferenceWindow.MainTextBoxDropShadowEffectShadowDepthNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));
        ConfigDBManager.UpdateSetting(command, configs, nameof(MainTextBoxDropShadowEffectBlurOpacity), preferenceWindow.MainTextBoxDropShadowEffectBlurOpacityNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));
        ConfigDBManager.UpdateSetting(command, configs, nameof(MainTextBoxDropShadowEffectColor), preferenceWindow.MainTextBoxDropShadowEffectColorButton.Tag.ToString());

        // We want the opaque color here
        ConfigDBManager.UpdateSetting(command, configs, MainWindowBackgroundColorSettingName,
            preferenceWindow.MainWindowBackgroundColorButton.Background.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, nameof(ChangeMainWindowBackgroundOpacityOnUnhover),
            preferenceWindow.ChangeMainWindowBackgroundOpacityOnUnhoverCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(MainWindowBackgroundOpacityOnUnhover),
            preferenceWindow.MainWindowBackgroundOpacityOnUnhoverNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, nameof(TextBoxIsReadOnly),
            preferenceWindow.TextBoxIsReadOnlyCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(AlwaysShowMainTextBoxCaret),
            preferenceWindow.AlwaysShowMainTextBoxCaretCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(CoreConfigManager.TextBoxTrimWhiteSpaceCharacters),
            preferenceWindow.TextBoxTrimWhiteSpaceCharactersCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(CoreConfigManager.TextBoxRemoveNewlines),
            preferenceWindow.TextBoxRemoveNewlinesCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(CoreConfigManager.CaptureTextFromClipboard),
            preferenceWindow.CaptureTextFromClipboardCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(CoreConfigManager.CaptureTextFromWebSocket),
            preferenceWindow.CaptureTextFromWebSocketCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(CoreConfigManager.AutoReconnectToWebSocket),
            preferenceWindow.AutoReconnectToWebSocketCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(CoreConfigManager.CaptureTextFromTsukikageWebsocket),
            preferenceWindow.CaptureTextFromTsukikageWebSocketCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(CoreConfigManager.IgnoreHoveredTsukikageTextForStats),
            preferenceWindow.IgnoreHoveredTsukikageTextForStatsCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(CoreConfigManager.AutoReconnectToTsukikageWebSocket),
            preferenceWindow.AutoReconnectToTsukikageWebSocketCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(OnlyCaptureTextWithJapaneseChars),
            preferenceWindow.OnlyCaptureTextWithJapaneseCharsCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(DisableLookupsForNonJapaneseCharsInMainWindow),
            preferenceWindow.DisableLookupsForNonJapaneseCharsInMainWindowCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(MainWindowFocusOnHover),
            preferenceWindow.MainWindowFocusOnHoverCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(ShowMainWindowBorderOnFocus),
            preferenceWindow.ShowMainWindowBorderOnFocusCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(SteppedBacklogWithMouseWheel),
            preferenceWindow.SteppedBacklogWithMouseWheelCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(MaxBacklogCapacity),
            preferenceWindow.MaxBacklogCapacityNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, nameof(AlwaysShowBacklog),
            preferenceWindow.AlwaysShowBacklogCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(AutoSaveBacklogBeforeClosing),
            preferenceWindow.AutoSaveBacklogBeforeClosingCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(AutoSaveSessionStatsBeforeClosing),
            preferenceWindow.AutoSaveSessionStatsBeforeClosingCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(SaveBacklogTimestamps),
            preferenceWindow.SaveBacklogTimestampsCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(TextToSpeechOnTextChange),
            preferenceWindow.TextToSpeechOnTextChangeCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(HidePopupsOnTextChange),
            preferenceWindow.HidePopupsOnTextChangeCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(DiscardIdenticalText),
            preferenceWindow.DiscardIdenticalTextCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(DiscardIdenticalTextAllBacklog),
            preferenceWindow.DiscardIdenticalTextAllBacklogCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(MergeSequentialTextsWhenTheyMatch),
            preferenceWindow.MergeSequentialTextsWhenTheyMatchCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(AllowPartialMatchingForTextMerge),
            preferenceWindow.AllowPartialMatchingForTextMergeCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(TextBoxUseCustomLineHeight),
            preferenceWindow.TextBoxUseCustomLineHeightCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(HideAllTitleBarButtonsWhenMouseIsNotOverTitleBar),
            preferenceWindow.ToggleHideAllTitleBarButtonsWhenMouseIsNotOverTitleBarCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(HorizontallyCenterMainWindowText),
            preferenceWindow.HorizontallyCenterMainWindowTextCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(MainWindowTextColor), preferenceWindow.TextBoxTextColorButton.Tag.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(MainWindowBacklogTextColor),
            preferenceWindow.TextBoxBacklogTextColorButton.Tag.ToString());

        ConfigDBManager.UpdateSetting(command, configs, MainWindowFontSizeSettingName,
            preferenceWindow.TextBoxFontSizeNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, MainWindowOpacitySettingName,
            preferenceWindow.MainWindowOpacityNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, nameof(Theme), preferenceWindow.ThemeComboBox.SelectedValue.ToString());
        ConfigDBManager.UpdateSetting(command, configs, nameof(MainWindowTextVerticalAlignment), preferenceWindow.MainWindowTextVerticalAlignmentComboBox.SelectedValue.ToString());
        ConfigDBManager.UpdateSetting(command, configs, nameof(MainTextBoxEffect), preferenceWindow.MainTextBoxEffectComboBox.SelectedValue.ToString());
        ConfigDBManager.UpdateSetting(command, configs, CoreConfigManager.MinimumLogLevelSettingName, preferenceWindow.MinimumLogLevelComboBox.SelectedValue.ToString());

        ConfigDBManager.UpdateSetting(command, configs, MainWindowFontSettingName, preferenceWindow.MainWindowFontComboBox.SelectedValue.ToString());

        ConfigDBManager.UpdateSetting(command, configs, MainWindowFontWeightSettingName, preferenceWindow.MainWindowFontWeightComboBox.SelectedValue.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(PopupFont), preferenceWindow.PopupFontComboBox.SelectedValue.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(CoreConfigManager.ForceSyncAnki),
            preferenceWindow.ForceSyncAnkiCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(CoreConfigManager.NotifyWhenMiningSucceeds),
            preferenceWindow.NotifyWhenMiningSucceedsCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(CoreConfigManager.AllowDuplicateCards),
            preferenceWindow.AllowDuplicateCardsCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(CoreConfigManager.CheckChildDecksForDuplicates),
            preferenceWindow.CheckChildDecksForDuplicatesCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(CoreConfigManager.CheckAllNoteTypesForDuplicates),
            preferenceWindow.CheckAllNoteTypesForDuplicatesCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(CoreConfigManager.CheckEntireCollectionForDuplicates),
            preferenceWindow.CheckEntireCollectionForDuplicatesCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(CoreConfigManager.DuplicateCheckIndependentOfMiningMode),
            preferenceWindow.DuplicateCheckIndependentOfMiningModeCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(CoreConfigManager.CheckForDuplicateCards),
            preferenceWindow.CheckForDuplicateCardsCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(AutoAdjustFontSizesOnResolutionChange),
            preferenceWindow.AutoAdjustFontSizesOnResolutionChangeCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(EnableMiningModeForDelayedLookups),
            preferenceWindow.EnableMiningModeForDelayedLookupsCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(HighlightLongestMatch),
            preferenceWindow.HighlightLongestMatchCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(AutoPlayAudio), preferenceWindow.AutoPlayAudioCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(GlobalHotKeys), preferenceWindow.GlobalHotKeysCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(StopIncreasingTimeAndCharStatsWhenMinimized),
            preferenceWindow.StopIncreasingTimeAndCharStatsWhenMinimizedCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(StripPunctuationBeforeCalculatingCharacterCount),
            preferenceWindow.StripPunctuationBeforeCalculatingCharacterCountCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(MineToFileInsteadOfAnki),
            preferenceWindow.MineToFileInsteadOfAnkiCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(CoreConfigManager.CheckForJLUpdatesOnStartUp),
            preferenceWindow.CheckForJLUpdatesOnStartUpCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(CoreConfigManager.TrackTermLookupCounts),
            preferenceWindow.TrackTermLookupCountsCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(AlwaysOnTop), preferenceWindow.AlwaysOnTopCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(RequireLookupKeyPress),
            preferenceWindow.RequireLookupKeyPressCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(DisableHotkeys), preferenceWindow.DisableHotkeysCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(Focusable), preferenceWindow.FocusableCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(RestoreFocusToPreviouslyActiveWindow), preferenceWindow.RestoreFocusToPreviouslyActiveWindowCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(TextOnlyVisibleOnHover),
            preferenceWindow.TextOnlyVisibleOnHoverCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(BlurTextOnUnhover),
            preferenceWindow.BlurTextOnUnhoverCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(AutoPauseOrResumeMpvOnHoverChange),
            preferenceWindow.AutoPauseOrResumeMpvOnHoverChangeCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(CoreConfigManager.AnkiIntegration),
            preferenceWindow.AnkiIntegrationCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(CoreConfigManager.AutoShowAnkiNoteAfterMining),
            preferenceWindow.AutoShowAnkiNoteAfterMiningCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(HighlightColor),
            preferenceWindow.HighlightColorButton.Tag.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(MaxNumResultsNotInMiningMode),
            preferenceWindow.MaxNumResultsNotInMiningModeNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));

        double popupMinWidth = preferenceWindow.PopupMinWidthNumericUpDown.Value;
        ConfigDBManager.UpdateSetting(command, configs, nameof(PopupMinWidth), popupMinWidth.ToString(CultureInfo.InvariantCulture));
        double popupMaxWidth = Math.Max(preferenceWindow.PopupMaxWidthNumericUpDown.Value, popupMinWidth);
        ConfigDBManager.UpdateSetting(command, configs, nameof(PopupMaxWidth), popupMaxWidth.ToString(CultureInfo.InvariantCulture));

        double popupMinHeight = preferenceWindow.PopupMinHeightNumericUpDown.Value;
        ConfigDBManager.UpdateSetting(command, configs, nameof(PopupMinHeight), popupMinHeight.ToString(CultureInfo.InvariantCulture));
        double popupMaxHeight = Math.Max(preferenceWindow.PopupMaxHeightNumericUpDown.Value, popupMinHeight);
        ConfigDBManager.UpdateSetting(command, configs, nameof(PopupMaxHeight), popupMaxHeight.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, nameof(FixedPopupPositioning),
            preferenceWindow.FixedPopupPositioningCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(FixedPopupRightPositioning),
            preferenceWindow.FixedPopupRightPositioningCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(FixedPopupBottomPositioning),
            preferenceWindow.FixedPopupBottomPositioningCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(FixedPopupXPosition),
            preferenceWindow.FixedPopupXPositionNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, nameof(FixedPopupYPosition),
            preferenceWindow.FixedPopupYPositionNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, nameof(PopupDynamicHeight),
            preferenceWindow.PopupDynamicHeightCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(PopupDynamicWidth),
            preferenceWindow.PopupDynamicWidthCheckBox.IsChecked.ToString());

        // We want the opaque color here
        ConfigDBManager.UpdateSetting(command, configs, nameof(PopupBackgroundColor),
            preferenceWindow.PopupBackgroundColorButton.Background.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, nameof(PrimarySpellingColor), preferenceWindow.PrimarySpellingColorButton.Tag.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(ReadingsColor), preferenceWindow.ReadingsColorButton.Tag.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(AlternativeSpellingsColor),
            preferenceWindow.AlternativeSpellingsColorButton.Tag.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(DefinitionsColor), preferenceWindow.DefinitionsColorButton.Tag.ToString());
        ConfigDBManager.UpdateSetting(command, configs, nameof(FrequencyColor), preferenceWindow.FrequencyColorButton.Tag.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(DeconjugationInfoColor),
            preferenceWindow.DeconjugationInfoColorButton.Tag.ToString());

        ConfigDBManager.UpdateSetting(command, configs, PopupOpacitySettingName,
            preferenceWindow.PopupOpacityNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, nameof(PrimarySpellingFontSize),
            preferenceWindow.PrimarySpellingFontSizeNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, nameof(ReadingsFontSize),
            preferenceWindow.ReadingsFontSizeNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, nameof(AlternativeSpellingsFontSize),
            preferenceWindow.AlternativeSpellingsFontSizeNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, nameof(DefinitionsFontSize),
            preferenceWindow.DefinitionsFontSizeNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, nameof(FrequencyFontSize),
            preferenceWindow.FrequencyFontSizeNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, nameof(DeconjugationInfoFontSize),
            preferenceWindow.DeconjugationInfoFontSizeNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, nameof(DictTypeFontSize),
            preferenceWindow.DictTypeFontSizeNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, nameof(AudioButtonFontSize),
            preferenceWindow.AudioButtonFontSizeNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, nameof(MiningButtonFontSize),
            preferenceWindow.MiningButtonFontSizeNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, nameof(MaxDelayBetweenCopiesForMergingMatchingSequentialTextsInMilliseconds),
            preferenceWindow.MaxDelayBetweenCopiesForMergingMatchingSequentialTextsInMillisecondsNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, nameof(MaxTextLengthToCapture),
            preferenceWindow.MaxTextLengthToCaptureNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, nameof(TextBoxCustomLineHeight),
            preferenceWindow.TextBoxCustomLineHeightNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, nameof(SeparatorColor), preferenceWindow.SeparatorColorButton.Tag.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(DictTypeColor), preferenceWindow.DictTypeColorButton.Tag.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(AudioButtonColor), preferenceWindow.AudioButtonColorButton.Tag.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(MiningButtonColor), preferenceWindow.MiningButtonColorButton.Tag.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(PopupFocusOnLookup),
            preferenceWindow.PopupFocusOnLookupCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(PopupXOffset),
            preferenceWindow.PopupXOffsetNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, nameof(PopupYOffset),
            preferenceWindow.PopupYOffsetNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, nameof(PopupXOffsetForVerticalText),
            preferenceWindow.PopupXOffsetForVerticalTextNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, nameof(PopupYOffsetForVerticalText),
            preferenceWindow.PopupYOffsetForVerticalTextNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, nameof(RepositionMainWindowOnTextChangeByBottomPosition),
            preferenceWindow.RepositionMainWindowOnTextChangeByBottomPositionCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(RepositionMainWindowOnTextChangeByRightPosition),
            preferenceWindow.RepositionMainWindowOnTextChangeByRightPositionCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(MainWindowFixedBottomPosition),
            preferenceWindow.MainWindowFixedBottomPositionNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, nameof(MainWindowFixedRightPosition),
            preferenceWindow.MainWindowFixedRightPositionNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, PopupPositionRelativeToCursorSettingName, preferenceWindow.PopupPositionRelativeToCursorComboBox.SelectedValue.ToString());
        ConfigDBManager.UpdateSetting(command, configs, PopupPositionRelativeToCursorForVerticalTextSettingName, preferenceWindow.PopupPositionRelativeToCursorForVerticalTextComboBox.SelectedValue.ToString());

        ConfigDBManager.UpdateSetting(command, configs, PopupFlipSettingName, preferenceWindow.PopupFlipComboBox.SelectedValue.ToString());
        ConfigDBManager.UpdateSetting(command, configs, PopupFlipForVerticalTextSettingName, preferenceWindow.PopupFlipForVerticalTextComboBox.SelectedValue.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(DisableLookupsForNonJapaneseCharsInPopups),
            preferenceWindow.DisableLookupsForNonJapaneseCharsInPopupsCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(HideDictTabsWithNoResults),
            preferenceWindow.HideDictTabsWithNoResultsCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(AutoHidePopupIfMouseIsNotOverIt),
            preferenceWindow.AutoHidePopupIfMouseIsNotOverItCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(AutoEnableMiningModeForMouseMove),
            preferenceWindow.AutoEnableMiningModeForMouseMoveCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(PopupDictionaryTabFontSize),
            preferenceWindow.PopupDictionaryTabFontSizeNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, nameof(AutoHidePopupIfMouseIsNotOverItDelayInMilliseconds),
            preferenceWindow.AutoHidePopupIfMouseIsNotOverItDelayInMillisecondsNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, nameof(AutoEnableMiningModeForMouseMoveDelayInMilliseconds),
            preferenceWindow.AutoEnableMiningModeForMouseMoveDelayInMillisecondsNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, nameof(CoreConfigManager.MinCharactersPerMinuteBeforeStoppingTimeTracking),
            preferenceWindow.MinCharactersPerMinuteBeforeStoppingTimeTrackingNumericUpDown.Value.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, nameof(AutoLookupFirstTermWhenTextIsCopiedFromClipboard),
            preferenceWindow.AutoLookupFirstTermWhenTextIsCopiedFromClipboardCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(AutoLookupFirstTermWhenTextIsCopiedFromWebSocket),
            preferenceWindow.AutoLookupFirstTermWhenTextIsCopiedFromWebSocketCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(AutoLookupFirstTermOnTextChangeOnlyWhenMainWindowIsMinimized),
            preferenceWindow.AutoLookupFirstTermOnTextChangeOnlyWhenMainWindowIsMinimizedCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(ShowDictionaryTabsInMiningMode),
            preferenceWindow.ShowDictionaryTabsInMiningModeCheckBox.IsChecked.ToString());

        ConfigDBManager.UpdateSetting(command, configs, LookupModeSettingName, preferenceWindow.LookupModeComboBox.SelectedValue.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(CoreConfigManager.LookupCategory), preferenceWindow.LookupCategoryComboBox.SelectedValue.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(LookupOnClickMouseButton),
            preferenceWindow.LookupOnClickMouseButtonComboBox.SelectedValue.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(MiningModeMouseButton),
            preferenceWindow.MiningModeMouseButtonComboBox.SelectedValue.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(MineMouseButton),
            preferenceWindow.MineMouseButtonComboBox.SelectedValue.ToString());

        ConfigDBManager.UpdateSetting(command, configs, nameof(MinePrimarySpellingMouseButton),
            preferenceWindow.MinePrimarySpellingMouseButtonComboBox.SelectedValue.ToString());

        DpiScale dpi = WindowsUtils.Dpi;
        ConfigDBManager.UpdateSetting(command, configs, MainWindowTopPositionSettingName,
            (MainWindow.Instance.Top * dpi.DpiScaleY).ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(command, configs, MainWindowLeftPositionSettingName,
            (MainWindow.Instance.Left * dpi.DpiScaleX).ToString(CultureInfo.InvariantCulture));

#pragma warning disable CA1849 // Call async methods when in an async method
        transaction.Commit();
#pragma warning restore CA1849 // Call async methods when in an async method

        ApplyPreferences(connection, configs);

        if (preferenceWindow.SetAnkiConfig)
        {
            await preferenceWindow.SaveMiningSetup().ConfigureAwait(false);
        }
    }

    public void SaveBeforeClosing(SqliteConnection connection)
    {
        using SqliteTransaction transaction = connection.BeginTransaction();

        ConfigDBManager.UpdateSetting(connection, MainWindowFontSizeSettingName,
            MainWindow.Instance.FontSizeSlider.Value.ToString(CultureInfo.InvariantCulture));

        ConfigDBManager.UpdateSetting(connection, MainWindowOpacitySettingName,
            MainWindow.Instance.OpacitySlider.Value.ToString(CultureInfo.InvariantCulture));

        double mainWindowHeight = MainWindowHeight > MainWindow.Instance.MinHeight
            ? MainWindowHeight <= SystemParameters.VirtualScreenHeight
                ? MainWindowHeight
                : SystemParameters.VirtualScreenHeight
            : MainWindow.Instance.MinHeight;
        ConfigDBManager.UpdateSetting(connection, nameof(MainWindowHeight), mainWindowHeight.ToString(CultureInfo.InvariantCulture));

        double mainWindowWidth = MainWindowWidth > MainWindow.Instance.MinWidth
            ? MainWindowWidth <= SystemParameters.VirtualScreenWidth
                ? MainWindowWidth
                : SystemParameters.VirtualScreenWidth
            : MainWindow.Instance.MinWidth;
        ConfigDBManager.UpdateSetting(connection, nameof(MainWindowWidth), mainWindowWidth.ToString(CultureInfo.InvariantCulture));

        Rectangle bounds = WindowsUtils.ActiveScreen.Bounds;
        DpiScale dpi = WindowsUtils.Dpi;
        double mainWindowTopPosition = MainWindow.Instance.Top >= SystemParameters.VirtualScreenTop
            ? MainWindow.Instance.Top + MainWindow.Instance.Height <= SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight
                ? MainWindow.Instance.Top * dpi.DpiScaleY
                : Math.Max(SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - MainWindow.Instance.Height) * dpi.DpiScaleY
            : bounds.Y;
        ConfigDBManager.UpdateSetting(connection, MainWindowTopPositionSettingName, mainWindowTopPosition.ToString(CultureInfo.InvariantCulture));

        double mainWindowLeftPosition = MainWindow.Instance.Left >= SystemParameters.VirtualScreenLeft
            ? MainWindow.Instance.Left + MainWindow.Instance.Width <= SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth
                ? MainWindow.Instance.Left * dpi.DpiScaleX
                : Math.Max(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - MainWindow.Instance.Width) * dpi.DpiScaleX
            : bounds.X;
        ConfigDBManager.UpdateSetting(connection, MainWindowLeftPositionSettingName, mainWindowLeftPosition.ToString(CultureInfo.InvariantCulture));

        transaction.Commit();
    }

    public static void InsertSettingsForMpvProfile(SqliteConnection connection, int mpvProfileId)
    {
        using SqliteTransaction transaction = connection.BeginTransaction();

        ConfigDBManager.InsertSetting(connection, nameof(AutoPauseOrResumeMpvOnHoverChange), bool.TrueString, mpvProfileId);
        ConfigDBManager.InsertSetting(connection, nameof(CoreConfigManager.CaptureTextFromWebSocket), bool.TrueString, mpvProfileId);
        ConfigDBManager.InsertSetting(connection, nameof(CoreConfigManager.AutoReconnectToWebSocket), bool.TrueString, mpvProfileId);
        ConfigDBManager.InsertSetting(connection, nameof(CoreConfigManager.CaptureTextFromClipboard), bool.FalseString, mpvProfileId);
        ConfigDBManager.InsertSetting(connection, nameof(OnlyCaptureTextWithJapaneseChars), bool.FalseString, mpvProfileId);
        ConfigDBManager.InsertSetting(connection, nameof(MainWindowDynamicHeight), bool.TrueString, mpvProfileId);
        ConfigDBManager.InsertSetting(connection, nameof(MainWindowDynamicWidth), bool.TrueString, mpvProfileId);
        ConfigDBManager.InsertSetting(connection, nameof(RepositionMainWindowOnTextChangeByRightPosition), bool.TrueString, mpvProfileId);
        ConfigDBManager.InsertSetting(connection, nameof(MainWindowFixedRightPosition), "0", mpvProfileId);
        ConfigDBManager.InsertSetting(connection, nameof(HorizontallyCenterMainWindowText), bool.TrueString, mpvProfileId);
        ConfigDBManager.InsertSetting(connection, nameof(HideAllTitleBarButtonsWhenMouseIsNotOverTitleBar), bool.TrueString, mpvProfileId);
        ConfigDBManager.InsertSetting(connection, nameof(TextOnlyVisibleOnHover), bool.FalseString, mpvProfileId);
        ConfigDBManager.InsertSetting(connection, MainWindowOpacitySettingName, "0.2", mpvProfileId);
        ConfigDBManager.InsertSetting(connection, nameof(MainWindowBackgroundOpacityOnUnhover), "0.2", mpvProfileId);
        ConfigDBManager.InsertSetting(connection, nameof(MainTextBoxEffect), "Outline", mpvProfileId);
        ConfigDBManager.InsertSetting(connection, nameof(MainTextBoxDropShadowEffectBlurOpacity), "100", mpvProfileId);
        ConfigDBManager.InsertSetting(connection, nameof(MainTextBoxDropShadowEffectShadowDepth), "1.5", mpvProfileId);
        ConfigDBManager.InsertSetting(connection, nameof(MainTextBoxDropShadowEffectBlurRadius), "1.5", mpvProfileId);

        transaction.Commit();
    }

    public static void InsertSettingsForTsukikageProfile(SqliteConnection connection, int tsukikageProfileId)
    {
        using SqliteTransaction transaction = connection.BeginTransaction();

        ConfigDBManager.InsertSetting(connection, nameof(CoreConfigManager.CaptureTextFromTsukikageWebsocket), bool.TrueString, tsukikageProfileId);
        ConfigDBManager.InsertSetting(connection, nameof(CoreConfigManager.IgnoreHoveredTsukikageTextForStats), bool.TrueString, tsukikageProfileId);
        ConfigDBManager.InsertSetting(connection, nameof(CoreConfigManager.AutoReconnectToTsukikageWebSocket), bool.TrueString, tsukikageProfileId);
        ConfigDBManager.InsertSetting(connection, nameof(HidePopupsOnTextChange), bool.FalseString, tsukikageProfileId);
        ConfigDBManager.InsertSetting(connection, nameof(DiscardIdenticalText), bool.TrueString, tsukikageProfileId);
        ConfigDBManager.InsertSetting(connection, nameof(DiscardIdenticalTextAllBacklog), bool.TrueString, tsukikageProfileId);
        ConfigDBManager.InsertSetting(connection, nameof(CoreConfigManager.CaptureTextFromClipboard), bool.FalseString, tsukikageProfileId);
        ConfigDBManager.InsertSetting(connection, nameof(HideAllTitleBarButtonsWhenMouseIsNotOverTitleBar), bool.TrueString, tsukikageProfileId);
        ConfigDBManager.InsertSetting(connection, nameof(TextOnlyVisibleOnHover), bool.TrueString, tsukikageProfileId);
        ConfigDBManager.InsertSetting(connection, nameof(ChangeMainWindowBackgroundOpacityOnUnhover), bool.TrueString, tsukikageProfileId);
        ConfigDBManager.InsertSetting(connection, nameof(AutoLookupFirstTermOnTextChangeOnlyWhenMainWindowIsMinimized), bool.FalseString, tsukikageProfileId);

        transaction.Commit();
    }
}
