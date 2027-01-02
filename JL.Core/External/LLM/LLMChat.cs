using System.Collections.ObjectModel;

namespace JL.Core.External.LLM;

public sealed class LLMChat(string title)
{
    public long? Id { get; internal set; }
    public string Title { get; } = title;
    public LLMThinkingLevel ThinkingLevel { get; set; } = LLMClient.DefaultThinkingLevel;
    public ObservableCollection<LLMMessage> Messages { get; internal init; } = [];
}
