using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using JL.Core.External.LLM;
using JL.Core.Utilities;
using Markdig;
using Markdig.Extensions.EmphasisExtras;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using MarkdownTable = Markdig.Extensions.Tables.Table;
using MarkdownTableRow = Markdig.Extensions.Tables.TableRow;
using RichTextBox = System.Windows.Controls.RichTextBox;

namespace JL.Windows.GUI;

internal static class LLMMarkdown
{
    private static readonly MarkdownPipeline s_pipeline = new MarkdownPipelineBuilder { MaximumNestingDepth = 32 }
        .DisableHtml()
        .UseCjkFriendlyEmphasis()
        .UseEmphasisExtras(EmphasisExtraOptions.Strikethrough)
        .UsePipeTables()
        .Build();

    private static readonly FontFamily s_codeFont = new("Consolas");

    public static readonly DependencyProperty MessageProperty = DependencyProperty.RegisterAttached(
        "Message", typeof(LLMMessage), typeof(LLMMarkdown), new PropertyMetadata(MessageChanged));

    public static LLMMessage? GetMessage(RichTextBox box) => (LLMMessage?)box.GetValue(MessageProperty);

    public static void SetMessage(RichTextBox box, LLMMessage? value) => box.SetValue(MessageProperty, value);

    private static void MessageChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        LLMMessage? previous = (LLMMessage?)e.OldValue;
        LLMMessage? message = (LLMMessage?)e.NewValue;
        // Thinking and usage updates can arrive without any new answer text.
        if (previous?.Role == message?.Role && previous?.Content == message?.Content)
        {
            return;
        }

        RichTextBox box = (RichTextBox)sender;
        using IDisposable change = box.DeclareChangeBlock();
        box.Document.PagePadding = new Thickness();
        BlockCollection blocks = box.Document.Blocks;
        if (message is { Role: "assistant", Content.Length: > 0 })
        {
            try
            {
                UpdateMarkdown(message.Content, previous?.Content, blocks);
                if (blocks.Count > 0)
                {
                    return;
                }
            }
            catch (Exception ex)
            {
                // A malformed reply must not prevent its chat from being reopened.
                LoggerManager.Logger.Warning("Could not format LLM response ({ErrorType})", ex.GetType().Name);
            }
        }

        blocks.Clear();
        if (message is { Content.Length: > 0 })
        {
            blocks.Add(new Paragraph(new Run(message.Content)) { Margin = new Thickness() });
        }
    }

    private static void UpdateMarkdown(string content, string? previous, BlockCollection blocks)
    {
        MarkdownDocument source = Markdown.Parse(content, s_pipeline);
        // A reference definition at the end can change links anywhere in the answer.
        bool reusable = source.GetLinkReferenceDefinitions(addGroup: false).Links.Count is 0;
        int keep = 0;
        if (reusable && previous is not null && content.StartsWith(previous, StringComparison.Ordinal))
        {
            // Always rebuild the last block. It may still grow or change type as tokens arrive.
            System.Windows.Documents.Block? current = blocks.FirstBlock;
            while (current?.NextBlock is not null && keep < source.Count
                && current.Tag is (Type type, SourceSpan span) && source[keep].GetType() == type && source[keep].Span == span)
            {
                keep++;
                current = current.NextBlock;
            }
        }

        if (keep is 0)
        {
            blocks.Clear();
        }
        else
        {
            while (blocks.Count > keep)
            {
                _ = blocks.Remove(blocks.LastBlock);
            }
        }

        AddBlocks(source, blocks, keep, reusable);
    }

    private static void AddBlocks(ContainerBlock source, BlockCollection destination, int start = 0, bool reusable = false)
    {
        for (int i = start; i < source.Count; i++)
        {
            Markdig.Syntax.Block block = source[i];
            System.Windows.Documents.Block element;
            switch (block)
            {
                case HeadingBlock heading:
                    Paragraph title = new()
                    {
                        FontWeight = FontWeights.SemiBold,
                        FontSize = heading.Level switch { 1 => 24, 2 => 21, 3 => 19, _ => 17 }
                    };
                    AddInlines(heading.Inline, title.Inlines);
                    element = title;
                    break;
                case ParagraphBlock paragraph:
                    Paragraph body = new();
                    AddInlines(paragraph.Inline, body.Inlines);
                    element = body;
                    break;
                case CodeBlock code:
                    element = new Paragraph(new Run(code.Lines.ToString()))
                    {
                        FontFamily = s_codeFont,
                        Padding = new Thickness(10, 8, 10, 8)
                    };
                    element.SetResourceReference(TextElement.BackgroundProperty, "RegionBrush");
                    break;
                case QuoteBlock quote:
                    Section section = new() { BorderThickness = new Thickness(3, 0, 0, 0), Padding = new Thickness(12, 2, 0, 2) };
                    section.SetResourceReference(Section.BorderBrushProperty, "PrimaryBrush");
                    AddBlocks(quote, section.Blocks);
                    element = section;
                    break;
                case ListBlock list:
                    element = CreateList(list);
                    break;
                case MarkdownTable table:
                    element = CreateTable(table);
                    break;
                case ThematicBreakBlock:
                    element = new Paragraph { BorderThickness = new Thickness(0, 1, 0, 0), FontSize = 1 };
                    element.SetResourceReference(Paragraph.BorderBrushProperty, "BorderBrush");
                    break;
                default:
                    continue;
            }

            element.Margin = new Thickness(0, destination.Count is 0 ? 0 : 10, 0, 0);
            if (reusable)
            {
                element.Tag = (block.GetType(), block.Span);
            }

            destination.Add(element);
        }
    }

    private static List CreateList(ListBlock source)
    {
        List list = new()
        {
            MarkerStyle = source.IsOrdered ? TextMarkerStyle.Decimal : TextMarkerStyle.Disc,
            Padding = new Thickness(26, 0, 0, 0)
        };
        if (source.IsOrdered && int.TryParse(source.OrderedStart, CultureInfo.InvariantCulture, out int start) && start > 0)
        {
            list.StartIndex = start;
        }

        foreach (ListItemBlock item in source.OfType<ListItemBlock>())
        {
            ListItem entry = new() { Margin = new Thickness(0, 2, 0, 2) };
            AddBlocks(item, entry.Blocks);
            list.ListItems.Add(entry);
        }

        return list;
    }

    private static Table CreateTable(MarkdownTable source)
    {
        Table table = new() { CellSpacing = 0 };
        TableRowGroup rows = new();
        table.RowGroups.Add(rows);
        foreach (MarkdownTableRow row in source.OfType<MarkdownTableRow>())
        {
            TableRow line = new();
            if (row.IsHeader)
            {
                line.FontWeight = FontWeights.SemiBold;
                line.SetResourceReference(TextElement.BackgroundProperty, "RegionBrush");
            }

            foreach (ContainerBlock cell in row.OfType<ContainerBlock>())
            {
                TableCell field = new() { BorderThickness = new Thickness(0.5), Padding = new Thickness(8, 5, 8, 5) };
                field.SetResourceReference(TableCell.BorderBrushProperty, "BorderBrush");
                AddBlocks(cell, field.Blocks);
                line.Cells.Add(field);
            }

            rows.Rows.Add(line);
        }

        return table;
    }

    private static void AddInlines(ContainerInline? source, InlineCollection destination)
    {
        for (Markdig.Syntax.Inlines.Inline? inline = source?.FirstChild; inline is not null; inline = inline.NextSibling)
        {
            switch (inline)
            {
                case LiteralInline literal:
                    destination.Add(new Run(literal.Content.ToString()));
                    break;
                case HtmlEntityInline entity:
                    destination.Add(new Run(entity.Transcoded.ToString()));
                    break;
                case LineBreakInline:
                    destination.Add(new LineBreak());
                    break;
                case CodeInline code:
                    Run run = new(code.Content) { FontFamily = s_codeFont };
                    run.SetResourceReference(TextElement.BackgroundProperty, "RegionBrush");
                    destination.Add(run);
                    break;
                case EmphasisInline emphasis:
                    Span span = emphasis.DelimiterChar is '~'
                        ? new Span { TextDecorations = TextDecorations.Strikethrough }
                        : emphasis.DelimiterCount is 2 ? new Bold() : new Italic();
                    AddInlines(emphasis, span.Inlines);
                    destination.Add(span);
                    break;
                case LinkInline link:
                    // Images are rendered as their alt text. Never fetch resources from a reply.
                    Span label = link.IsImage ? new Span() : CreateLink(link.Url);
                    if (link.FirstChild is null)
                    {
                        label.Inlines.Add(new Run(link.IsImage ? "[Image]" : link.Url));
                    }
                    else
                    {
                        AddInlines(link, label.Inlines);
                    }

                    destination.Add(label);
                    break;
                case AutolinkInline auto:
                    Span address = CreateLink(auto.Url);
                    address.Inlines.Add(new Run(auto.Url));
                    destination.Add(address);
                    break;
                default:
                    break;
            }
        }
    }

    private static Span CreateLink(string? destination)
    {
        return Uri.TryCreate(destination, UriKind.Absolute, out Uri? uri) && uri.Scheme is "http" or "https"
            ? new Hyperlink { NavigateUri = uri, ToolTip = uri.AbsoluteUri }
            : new Span();
    }
}
