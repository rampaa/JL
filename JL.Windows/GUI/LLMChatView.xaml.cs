using System.ComponentModel;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Navigation;
using System.Windows.Threading;
using JL.Core.Config;
using JL.Core.External.LLM;
using JL.Core.Frontend;
using JL.Windows.Config;
using JL.Windows.GUI.Notification;
using JL.Windows.Utilities;
using Microsoft.Data.Sqlite;

namespace JL.Windows.GUI;

internal sealed partial class LLMChatView
{
    private readonly LLMChat _chat;
    private readonly int _profileId;
    private CancellationTokenSource? _request;
    private bool _scrollToLatest = true;
    private bool _followStream;
    private bool AwaitingAnswer => _chat.Messages[^1].Role == "user";

    public event EventHandler? ChatActivity;

    public LLMChatView(LLMChat chat, int profileId)
    {
        _chat = chat;
        _profileId = profileId;
        InitializeComponent();
        ThinkingLevel.ItemsSource = Enum.GetValues<LLMThinkingLevel>();
        ThinkingLevel.SelectedItem = chat.ThinkingLevel;
        ThinkingLevel.SelectionChanged += ThinkingLevel_SelectionChanged;
        foreach (LLMMessage message in chat.Messages)
        {
            _ = Messages.Items.Add(new ChatItem(message));
        }

        ShowUsage(AwaitingAnswer ? null : chat.Messages[^1]);
        UpdateControls(AwaitingAnswer ? "No response saved. Retry to send this message." : "");
    }

    private void ThinkingLevel_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ThinkingLevel.SelectedItem is LLMThinkingLevel level && level != _chat.ThinkingLevel)
        {
            _chat.ThinkingLevel = level;
            SaveChat(updateRecency: false);
        }
    }

    private void ShowUsage(LLMMessage? response)
    {
        if (response?.Usage is not LLMUsage usage)
        {
            Usage.Text = response is null ? "" : "Token usage unavailable";
            Usage.ToolTip = null;
            return;
        }

        List<string> stats = [];
        if (usage.TokensPerSecond is double speed)
        {
            stats.Add($"{speed:N1} tokens/s{(usage.IsRequestAverage ? " avg" : "")}");
        }

        if (usage.TotalTokens is int total)
        {
            stats.Add(usage.ContextLength is > 0
                ? $"Context {total:N0} / {usage.ContextLength:N0} ({(double)total / usage.ContextLength:P0})"
                : $"Context {total:N0} tokens");
        }
        else if (usage.PromptTokens is int prompt)
        {
            stats.Add($"{prompt:N0} input tokens");
        }
        else if (usage.CompletionTokens is int completion)
        {
            stats.Add($"{completion:N0} output tokens");
        }

        Usage.Text = string.Join("  ·  ", stats);
        string counts = usage is { PromptTokens: int input, CompletionTokens: int output }
            ? $"{input:N0} input + {output:N0} output tokens. " : "";
        Usage.ToolTip = counts + "JL sends the full conversation with each follow-up."
            + (usage is { IsRequestAverage: true, TokensPerSecond: not null } ? " Average speed includes the wait for the first token." : "");
    }

    private void Message_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        e.Handled = true;
        if (e.Uri.Scheme is "http" or "https")
        {
            try
            {
                WindowsUtils.SearchWithBrowser(e.Uri.AbsoluteUri);
            }
            catch (Win32Exception)
            {
                NotificationManager.Notify(NotificationLevel.Error, "Could not open this link in the browser.");
            }
        }
    }

    private void Messages_Loaded(object sender, RoutedEventArgs e)
    {
        if (_scrollToLatest)
        {
            ScrollToLatestMessage();
        }
    }

    private void History_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (_request is null || !ReferenceEquals(e.OriginalSource, History))
        {
            return;
        }

        if (e.VerticalChange < 0 || (e.ExtentHeightChange is 0 && e.VerticalChange > 0))
        {
            _followStream = History.ScrollableHeight - History.VerticalOffset < 1;
        }
        else if (_followStream && e.ExtentHeightChange is not 0)
        {
            History.ScrollToBottom();
        }
    }

    private void ScrollToLatestMessage()
    {
        _scrollToLatest = true;
        _ = Dispatcher.InvokeAsync(() =>
        {
            if (Messages.IsVisible && Messages.ItemContainerGenerator.ContainerFromIndex(Messages.Items.Count - 1) is FrameworkElement latest)
            {
                // Keep the beginning of a long answer visible.
                History.ScrollToVerticalOffset(latest.TranslatePoint(default, Messages).Y);
                _scrollToLatest = false;
            }
        }, DispatcherPriority.Loaded);
    }

    private void SaveChat(bool updateRecency = true)
    {
        try
        {
            using SqliteConnection connection = ConfigDBManager.CreateReadWriteDBConnection();
            LLMChatDBUtils.Save(connection, _profileId, _chat, updateRecency);
        }
        catch (SqliteException)
        {
            NotificationManager.Notify(NotificationLevel.Error, "Could not save this LLM chat. Changes may be lost when you close the window.");
        }

        if (updateRecency)
        {
            ChatActivity?.Invoke(this, EventArgs.Empty);
        }
    }

    private void UpdateControls(string status)
    {
        Status.Text = status;
        Status.Visibility = status.Length is 0 ? Visibility.Collapsed : Visibility.Visible;
        ThinkingLevel.IsEnabled = _request is null;
        Reply.IsEnabled = !AwaitingAnswer;
        ActionButton.Content = _request is not null ? "Stop" : AwaitingAnswer ? "Retry" : "Send";
        ActionButton.IsEnabled = AwaitingAnswer || !string.IsNullOrWhiteSpace(Reply.Text);
    }

    public async Task RequestResponse()
    {
        ConfigManager config = ConfigManager.Instance;
        SaveChat();
        ShowUsage(null);
        ScrollToLatestMessage();
        if (!LLMClient.TryGetEndpoint(config.LLMAddress, out Uri? endpoint))
        {
            UpdateControls("Check the server URL in Preferences → LLM.");
            return;
        }

        using CancellationTokenSource request = new();
        _request = request;
        _followStream = true;
        UpdateControls($"Waiting for {config.LLMModel}…");
        ChatItem pending = new(new LLMMessage("assistant", ""), false);
        Progress<LLMMessage> progress = new(message =>
        {
            if (ReferenceEquals(_request, request) && !request.IsCancellationRequested)
            {
                if (pending.Message.Content.Length is 0 && (pending.Message.Thinking is null || message.Content.Length > 0))
                {
                    UpdateControls(message.Content.Length is 0 ? "Thinking…" : "Generating…");
                }

                pending.Update(message, false);
                if (message.Usage is not null)
                {
                    ShowUsage(message);
                }
            }
        });
        _ = Messages.Items.Add(pending);
        string status = "";
        try
        {
            LLMMessage response = await LLMClient.CompleteChat(endpoint, config.LLMModel, config.LLMApiKey, _chat, progress, request.Token).ConfigureAwait(true);
            request.Token.ThrowIfCancellationRequested();
            pending.Update(response, true);
            _chat.Messages.Add(response);
            SaveChat();
        }
        catch (OperationCanceledException)
        {
            status = request.IsCancellationRequested ? "Request stopped." : "The server took too long to respond.";
        }
        catch (LLMException ex)
        {
            status = ex.Message;
        }
        catch (IOException)
        {
            status = request.IsCancellationRequested ? "Request stopped." : "Connection interrupted. Retry to request the answer again.";
        }
        catch (HttpRequestException ex)
        {
            status = ex.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                ? "Access denied. Check your API key in Preferences → LLM."
                : ex.StatusCode is null
                    ? "Could not connect. Check that the server is running and verify the URL in Preferences → LLM."
                    : $"The server returned HTTP {(int)ex.StatusCode}. Check the model and URL in Preferences → LLM.";
        }
        catch (JsonException)
        {
            status = "No readable assistant message. Check that the server supports OpenAI Chat Completions.";
        }
        catch (FormatException)
        {
            status = "Check the API key in Preferences → LLM.";
        }
        finally
        {
            _request = null;
            if (!pending.IsComplete)
            {
                Messages.Items.Remove(pending);
            }

            ShowUsage(AwaitingAnswer ? null : _chat.Messages[^1]);
            UpdateControls(status);
            if (IsVisible && Window.GetWindow(this)?.IsActive is true)
            {
                _ = Reply.Focus();
            }
        }
    }

    public void CancelRequest()
    {
        _request?.Cancel();
    }

    private async void ActionButton_Click(object sender, RoutedEventArgs e)
    {
        if (_request is not null)
        {
            CancelRequest();
            return;
        }

        await SendOrRetry().ConfigureAwait(true);
    }

    private async void Reply_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter && Keyboard.Modifiers is ModifierKeys.None)
        {
            e.Handled = true;
            await SendOrRetry().ConfigureAwait(true);
        }
    }

    private Task SendOrRetry()
    {
        if (!AwaitingAnswer)
        {
            string message = Reply.Text.Trim();
            if (message.Length is 0)
            {
                return Task.CompletedTask;
            }

            LLMMessage question = new("user", message);
            _chat.Messages.Add(question);
            _ = Messages.Items.Add(new ChatItem(question));
            Reply.Clear();
        }

        return RequestResponse();
    }

    private void Reply_TextChanged(object sender, TextChangedEventArgs e)
    {
        ActionButton.IsEnabled = !string.IsNullOrWhiteSpace(Reply.Text);
    }

    // Keep the same item while streaming so opening Thinking survives subsequent chunks.
    private sealed class ChatItem(LLMMessage message, bool isComplete = true) : INotifyPropertyChanged
    {
        public LLMMessage Message { get; private set; } = message;
        public bool IsComplete { get; private set; } = isComplete;
        public LLMMessage? Completed => IsComplete ? Message : null;
        public bool HasThinking => Message.Thinking is not null;
        public bool HasPreview => !IsComplete && Message.Content.Length > 0;
        public event PropertyChangedEventHandler? PropertyChanged;

        public void Update(LLMMessage value, bool complete)
        {
            Message = value;
            IsComplete = complete;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
        }
    }
}
