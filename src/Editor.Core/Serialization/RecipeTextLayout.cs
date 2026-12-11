using System.Text;
using System.Text.RegularExpressions;
using Tomlyn;
using Tomlyn.Model;

namespace Editor.Core.Serialization;

// A deliberately conservative source editor for the game's top-level inline-table recipe.
// Never treats a brace inside a string, comment or nested value as a row boundary.
internal sealed class RecipeTextLayout
{
    internal sealed record Row(int Start, int End, int Comma);
    internal sealed record Edit(int Start, int End, string Text);
    internal int Open { get; }
    internal int Close { get; }
    internal List<Row> Rows { get; }
    private RecipeTextLayout(int open, int close, List<Row> rows)
    { Open = open; Close = close; Rows = rows; }

    internal static RecipeTextLayout Find(string text, TomlArray expected)
    {
        RecipeTextLayout? match = null;
        // Game output uses a bare root key. Verify each candidate against the actual
        // parsed recipe, so a comment or multiline string cannot silently be edited.
        foreach (Match m in Regex.Matches(text, @"(?m)^[ \t]*recipe[ \t]*=[ \t]*"))
        {
            int start = m.Index + m.Length;
            if (start >= text.Length || text[start] != '[') continue;
            RecipeTextLayout candidate;
            TomlTable? parsed;
            try
            {
                candidate = Scan(text, start);
                if (candidate.Rows.Count != expected.Count) continue;
                parsed = TomlSerializer.Deserialize<TomlTable>("recipe = " + text.Substring(start, candidate.Close - start + 1));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { continue; }
            if (parsed == null || !parsed.TryGetValue("recipe", out var array) || !TomlInlineValue.Equal(array, expected)) continue;
            if (match != null) throw new InvalidDataException("Ambiguous recipe array; source not modified.");
            match = candidate;
        }
        return match ?? throw new InvalidDataException("Cannot safely locate a top-level inline recipe array. Source not modified.");
    }

    private static RecipeTextLayout Scan(string text, int open)
    {
        var rows = new List<Row>();
        int p = open + 1;
        while (true)
        {
            Trivia(text, ref p);
            if (p >= text.Length) throw new InvalidDataException("Unclosed recipe array.");
            if (text[p] == ']') return new RecipeTextLayout(open, p, rows);
            if (text[p] != '{') throw new InvalidDataException("Expected inline recipe table.");
            int start = p, end = BalancedEnd(text, p);
            p = end; Trivia(text, ref p);
            int comma = -1;
            if (p < text.Length && text[p] == ',') { comma = p; p++; }
            else if (p >= text.Length || text[p] != ']') throw new InvalidDataException("Expected recipe row separator.");
            rows.Add(new Row(start, end, comma));
        }
    }

    private static void Trivia(string text, ref int p)
    {
        while (p < text.Length)
        {
            if (char.IsWhiteSpace(text[p])) { p++; continue; }
            if (text[p] != '#') break;
            while (p < text.Length && text[p] != '\n' && text[p] != '\r') p++;
        }
    }

    private static int BalancedEnd(string text, int start)
    {
        var stack = new Stack<char>();
        int p = start;
        while (p < text.Length)
        {
            char c = text[p];
            if (c == '"' || c == '\'') { p = StringEnd(text, p); continue; }
            if (c == '#') { Trivia(text, ref p); continue; }
            if (c == '[' || c == '{') stack.Push(c == '[' ? ']' : '}');
            else if (c == ']' || c == '}')
            {
                if (stack.Count == 0 || stack.Pop() != c) throw new InvalidDataException("Unbalanced recipe value.");
                if (stack.Count == 0) return p + 1;
            }
            p++;
        }
        throw new InvalidDataException("Unclosed recipe table.");
    }

    private static int StringEnd(string text, int start)
    {
        char quote = text[start];
        bool multi = start + 2 < text.Length && text[start + 1] == quote && text[start + 2] == quote;
        int p = start + (multi ? 3 : 1);
        while (p < text.Length)
        {
            if (quote == '"' && text[p] == '\\') { p += 2; continue; }
            if (text[p] == quote)
            {
                if (!multi) return p + 1;
                int end = p;
                while (end < text.Length && text[end] == quote) end++;
                if (end - p >= 3) return end;
                p = end; continue;
            }
            p++;
        }
        throw new InvalidDataException("Unclosed recipe string.");
    }

    internal string RowText(string text, int index)
    {
        var row = Rows[index];
        return text.Substring(row.Start, row.End - row.Start);
    }

    internal static string Apply(string text, IEnumerable<Edit> edits)
    {
        var output = new StringBuilder(text.Length + 1024);
        int cursor = 0;
        foreach (var e in edits.OrderBy(e => e.Start).ThenBy(e => e.End))
        {
            if (e.Start < cursor || e.End < e.Start || e.End > text.Length)
                throw new InvalidDataException("Overlapping source edits; source not modified.");
            output.Append(text, cursor, e.Start - cursor);
            output.Append(e.Text); cursor = e.End;
        }
        output.Append(text, cursor, text.Length - cursor);
        return output.ToString();
    }
}
