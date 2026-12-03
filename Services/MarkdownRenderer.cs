using System.Text;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using MediaColor = System.Windows.Media.Color;

namespace SceneDirector.Services;

/// <summary>
/// 轻量 Markdown 渲染器：支持标题、粗体、斜体、行内代码、列表、引用和分隔线，
/// 用于文字场景的叠加或独占输出。
/// </summary>
public static class MarkdownRenderer
{
    public static FlowDocument Create(string markdown, MediaColor color, double fontSize)
    {
        var document = new FlowDocument
        {
            FontSize = fontSize,
            Foreground = new SolidColorBrush(color),
            FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI, Segoe UI"),
            PagePadding = new Thickness(0),
            LineHeight = fontSize * 1.45
        };

        var lines = (markdown ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        List? currentList = null;
        var listOrdered = false;

        foreach (var raw in lines)
        {
            var line = raw.TrimEnd();
            if (string.IsNullOrWhiteSpace(line))
            {
                currentList = null;
                continue;
            }

            if (line.StartsWith("---", StringComparison.Ordinal) && line.Trim('-').Length == 0)
            {
                currentList = null;
                document.Blocks.Add(new Paragraph(new Run(string.Empty))
                {
                    BorderBrush = new SolidColorBrush(MediaColor.FromArgb(90, 143, 163, 184)),
                    BorderThickness = new Thickness(0, 0, 0, 1),
                    Margin = new Thickness(0, fontSize * 0.4, 0, fontSize * 0.4)
                });
                continue;
            }

            if (line.StartsWith("# ", StringComparison.Ordinal))
            {
                currentList = null;
                document.Blocks.Add(CreateParagraph(line[2..], color, fontSize * 1.7, FontWeights.Bold));
                continue;
            }
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                currentList = null;
                document.Blocks.Add(CreateParagraph(line[3..], color, fontSize * 1.4, FontWeights.SemiBold));
                continue;
            }
            if (line.StartsWith("### ", StringComparison.Ordinal))
            {
                currentList = null;
                document.Blocks.Add(CreateParagraph(line[4..], color, fontSize * 1.2, FontWeights.SemiBold));
                continue;
            }

            if (line.StartsWith("> ", StringComparison.Ordinal))
            {
                currentList = null;
                var quote = CreateParagraph(line[2..], MediaColor.FromArgb(220, 207, 224, 239), fontSize, FontWeights.Normal);
                quote.FontStyle = FontStyles.Italic;
                quote.BorderBrush = new SolidColorBrush(MediaColor.FromArgb(160, 79, 209, 197));
                quote.BorderThickness = new Thickness(4, 0, 0, 0);
                quote.Padding = new Thickness(fontSize * 0.5, 0, 0, 0);
                document.Blocks.Add(quote);
                continue;
            }

            var isBullet = line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal);
            var isNumbered = TryParseNumbered(line, out var numberedText);
            if (isBullet || isNumbered)
            {
                if (currentList is null || listOrdered != isNumbered)
                {
                    currentList = new List
                    {
                        MarkerStyle = isNumbered ? TextMarkerStyle.Decimal : TextMarkerStyle.Disc,
                        Margin = new Thickness(fontSize * 0.6, 0, 0, fontSize * 0.3),
                        Padding = new Thickness(0)
                    };
                    listOrdered = isNumbered;
                    document.Blocks.Add(currentList);
                }
                var itemText = isNumbered ? numberedText : line[2..];
                var item = new ListItem(CreateParagraph(itemText, color, fontSize, FontWeights.Normal));
                currentList.ListItems.Add(item);
                continue;
            }

            currentList = null;
            document.Blocks.Add(CreateParagraph(line, color, fontSize, FontWeights.Normal));
        }

        if (document.Blocks.Count == 0)
            document.Blocks.Add(new Paragraph(new Run(string.Empty)) { Margin = new Thickness(0) });

        return document;
    }

    private static bool TryParseNumbered(string line, out string text)
    {
        text = string.Empty;
        var dot = line.IndexOf(". ", StringComparison.Ordinal);
        if (dot <= 0 || dot > 3) return false;
        for (var i = 0; i < dot; i++)
            if (!char.IsDigit(line[i])) return false;
        text = line[(dot + 2)..];
        return true;
    }

    private static Paragraph CreateParagraph(string text, MediaColor color, double fontSize, FontWeight weight)
    {
        var paragraph = new Paragraph
        {
            FontSize = fontSize,
            FontWeight = weight,
            Margin = new Thickness(0, 0, 0, fontSize * 0.35)
        };
        AddInlines(paragraph.Inlines, text, color);
        return paragraph;
    }

    private static void AddInlines(InlineCollection inlines, string text, MediaColor color)
    {
        var buffer = new StringBuilder();
        var index = 0;

        void Flush()
        {
            if (buffer.Length == 0) return;
            inlines.Add(new Run(buffer.ToString()));
            buffer.Clear();
        }

        while (index < text.Length)
        {
            if (text[index] == '`')
            {
                var end = text.IndexOf('`', index + 1);
                if (end > index)
                {
                    Flush();
                    inlines.Add(new Run(text[(index + 1)..end])
                    {
                        FontFamily = new System.Windows.Media.FontFamily("Consolas, Microsoft YaHei UI"),
                        Background = new SolidColorBrush(MediaColor.FromArgb(36, color.R, color.G, color.B))
                    });
                    index = end + 1;
                    continue;
                }
            }

            if (index + 1 < text.Length && text[index] == '*' && text[index + 1] == '*')
            {
                var end = text.IndexOf("**", index + 2, StringComparison.Ordinal);
                if (end > index)
                {
                    Flush();
                    inlines.Add(new Bold(new Run(text[(index + 2)..end])));
                    index = end + 2;
                    continue;
                }
            }

            if (text[index] == '*')
            {
                var end = text.IndexOf('*', index + 1);
                if (end > index)
                {
                    Flush();
                    inlines.Add(new Italic(new Run(text[(index + 1)..end])));
                    index = end + 1;
                    continue;
                }
            }

            buffer.Append(text[index]);
            index++;
        }

        Flush();
    }
}
