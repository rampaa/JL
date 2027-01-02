using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using JL.Core.Config;
using JL.Core.External.LLM;
using JL.Core.Frontend;
using JL.Windows.Config;
using JL.Windows.GUI.Notification;
using JL.Windows.Utilities;
using Microsoft.Data.Sqlite;
using TabItem = HandyControl.Controls.TabItem;

namespace JL.Windows.GUI;

internal sealed partial class LLMWindow
{
    private static LLMWindow? s_instance;
    private readonly int _profileId = ProfileUtils.CurrentProfileId;

    private LLMWindow()
    {
        InitializeComponent();
        Owner = MainWindow.Instance;
        try
        {
            using SqliteConnection connection = ConfigDBManager.CreateReadWriteDBConnection();
            foreach (LLMChat chat in LLMChatDBUtils.Load(connection, _profileId, ConfigManager.Instance.LLMDefaultThinkingLevel))
            {
                _ = AddTab(chat);
            }

            ChatTabs.SelectedIndex = ChatTabs.Items.Count - 1;
        }
        catch (SqliteException)
        {
            NotificationManager.Notify(NotificationLevel.Error, "Could not load saved LLM chats.");
        }
    }

    public static LLMWindow Open()
    {
        s_instance ??= new LLMWindow();
        s_instance.Show();
        if (s_instance.WindowState is WindowState.Minimized)
        {
            s_instance.WindowState = WindowState.Normal;
        }

        _ = s_instance.Activate();
        return s_instance;
    }

    public static void CloseIfOpen()
    {
        s_instance?.Close();
    }

    public Task StartChat(string selection, string prompt)
    {
        LLMChat chat = new(selection)
        {
            ThinkingLevel = ConfigManager.Instance.LLMDefaultThinkingLevel,
            Messages = { new LLMMessage("user", prompt) }
        };
        TabItem tab = AddTab(chat);
        ChatTabs.SelectedItem = tab;
        return ((LLMChatView)tab.Content).RequestResponse();
    }

    private TabItem AddTab(LLMChat chat)
    {
        LLMChatView view = new(chat, _profileId);
        TabItem tab = new() { Header = chat.Title.ReplaceLineEndings(" "), ToolTip = chat.Messages[0].Content, Content = view };
        view.DeleteButton.Click += (_, _) => DeleteChat(tab, view, chat);
        view.ChatActivity += (_, _) => MoveToMostRecent(tab);
        _ = ChatTabs.Items.Add(tab);
        EmptyState.Visibility = Visibility.Collapsed;
        return tab;
    }

    private void MoveToMostRecent(TabItem tab)
    {
        int index = ChatTabs.Items.IndexOf(tab);
        if (index >= 0 && index < ChatTabs.Items.Count - 1)
        {
            object selected = ChatTabs.SelectedItem;
            ChatTabs.Items.RemoveAt(index);
            // HandyControl caches header positions by item count. Let it measure the removal before re-adding the tab.
            ChatTabs.UpdateLayout();
            _ = ChatTabs.Items.Add(tab);
            ChatTabs.SelectedItem = selected;
        }
    }

    private void ChatTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, sender) && ChatTabs.SelectedItem is TabItem tab)
        {
            _ = Dispatcher.InvokeAsync(tab.BringIntoView, DispatcherPriority.Loaded);
        }
    }

    private void DeleteChat(TabItem tab, LLMChatView view, LLMChat chat)
    {
        if (!WindowsUtils.ShowYesNoDialog("Permanently delete this chat and its saved messages?", "Delete chat", this))
        {
            return;
        }

        if (chat.Id is long id)
        {
            try
            {
                using SqliteConnection connection = ConfigDBManager.CreateReadWriteDBConnection();
                LLMChatDBUtils.Delete(connection, _profileId, id);
            }
            catch (SqliteException)
            {
                NotificationManager.Notify(NotificationLevel.Error, "Could not delete the saved chat.");
                return;
            }
        }

        view.CancelRequest();
        ChatTabs.Items.Remove(tab);
        if (ChatTabs.Items.Count is 0)
        {
            EmptyState.Visibility = Visibility.Visible;
        }
    }

    private void Window_Closed(object sender, EventArgs e)
    {
        s_instance = null;
        foreach (TabItem tab in ChatTabs.Items.Cast<TabItem>())
        {
            ((LLMChatView)tab.Content).CancelRequest();
        }
    }
}
