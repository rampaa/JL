using System.Text.RegularExpressions;
using JL.Core.Japanese;

namespace JL.Core.External.LLM;

public static partial class LLMPrompt
{
    public const string DefaultTemplate = "Using English, explain the usage of \"{word}\" in the sentence \"{sentence}\", for a language learner.";

    public static string Format(string template, ReadOnlySpan<char> text, int selectionStart, int selectionLength)
    {
        ReadOnlySpan<char> selection = text.Slice(selectionStart, selectionLength);
        selectionStart += selection.Length - selection.TrimStart().Length;
        string selectedText = selection.Trim().ToString();
        ArgumentException.ThrowIfNullOrWhiteSpace(selectedText);
        string sentence = JapaneseUtils.FindSentenceForSelection(text, selectionStart, selectedText.Length);

        // Substitute in one pass so braces in the captured text stay literal.
        return Placeholder().Replace(template, match => match.Value == "{word}" ? selectedText : sentence);
    }

    [GeneratedRegex(@"\{(?:word|sentence)\}")]
    private static partial Regex Placeholder();
}
