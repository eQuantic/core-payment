namespace eQuantic.Payment.Abstractions;

/// <summary>Fits a text into the lines a gateway gives it, such as a boleto's instructions.</summary>
public static class TextLines
{
    /// <summary>
    /// <paramref name="text"/> over at most <paramref name="count"/> lines of at most <paramref name="width"/> characters.
    /// It breaks where the text itself does and between words. When that takes more lines than there are, it fills each
    /// one to its last character instead, and only what still does not fit is left out.
    /// </summary>
    public static IReadOnlyList<string> Wrap(string? text, int width, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegative(count);

        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .SelectMany(line => BetweenWords(line, width))
            .ToList();
        if (lines.Count <= count)
        {
            return lines;
        }

        var whole = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return [.. whole.Chunk(width).Take(count).Select(chunk => new string(chunk).Trim())];
    }

    private static IEnumerable<string> BetweenWords(string line, int width)
    {
        while (line.Length > width)
        {
            // The space may be the character right after a full line. A word longer than the line is cut.
            var space = line.LastIndexOf(' ', width);
            var end = space > 0 ? space : width;
            yield return line[..end].TrimEnd();
            line = line[end..].TrimStart();
        }

        if (line.Length > 0)
        {
            yield return line;
        }
    }
}
