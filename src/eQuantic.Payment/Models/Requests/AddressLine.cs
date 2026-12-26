namespace eQuantic.Payment.Models.Requests;

/// <summary>The street, the number and the neighborhood of an address written in one line.</summary>
internal readonly record struct AddressLine(string Street, string? Number, string? Neighborhood)
{
    /// <summary>How an address without a number is written in Brazil (<c>sem número</c>).</summary>
    public const string NoNumber = "S/N";

    private static readonly string[] Separators = [",", " - ", " – "];

    /// <summary>
    /// Reads <paramref name="line"/>, whose parts are separated by commas or by a hyphen between spaces: the street,
    /// then the number, which is the first later part that starts with a digit or says there is none, then what is left,
    /// the neighborhood. A line that starts with nothing but a number, as Pagar.me documents its own, is read in that
    /// order. A line with one part is all street: nothing is guessed out of it.
    /// </summary>
    public static AddressLine Read(string? line)
    {
        var parts = (line ?? string.Empty)
            .Split(Separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

        if (parts.Count < 2)
        {
            return new AddressLine(parts.FirstOrDefault() ?? string.Empty, null, null);
        }

        var numberAt = IsOnlyANumber(parts[0]) ? 0 : parts.FindIndex(1, IsNumber);
        var number = numberAt < 0 ? null : parts[numberAt];
        if (numberAt >= 0)
        {
            parts.RemoveAt(numberAt);
        }

        return new AddressLine(
            parts[0],
            number is null ? null : SaysNoNumber(number) ? NoNumber : number,
            parts.Count > 1 ? string.Join(", ", parts.Skip(1)) : null);
    }

    private static bool IsNumber(string part) => char.IsAsciiDigit(part[0]) || SaysNoNumber(part);

    // "375" and "375A", and not "25 de Março", which is a street.
    private static bool IsOnlyANumber(string part)
    {
        var digits = part.TakeWhile(char.IsAsciiDigit).Count();
        return digits > 0 && (digits == part.Length || (digits == part.Length - 1 && char.IsLetter(part[^1])));
    }

    // "S/N", "s/nº", "SN."
    private static bool SaysNoNumber(string part) => part.TrimEnd('º', '°', '.').ToUpperInvariant() is "S/N" or "SN";
}
