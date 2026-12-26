namespace eQuantic.Payment.Models.Requests;

/// <summary>
/// Provider-agnostic postal address. Required by some providers for boleto
/// (e.g. Stripe requires full billing address); optional otherwise.
/// </summary>
public sealed class AddressRequest
{
    /// <summary>
    /// The street, the number and the neighborhood in one line, separated by commas or by a hyphen between spaces:
    /// <c>Avenida Paulista, 1000, Bela Vista</c>. Each gateway gets them in its own fields, from <see cref="Street"/>,
    /// <see cref="Number"/> and <see cref="Neighborhood"/>; a boleto usually needs the three.
    /// </summary>
    public required string Line1 { get; init; }

    /// <summary>Complement / reference.</summary>
    public string? Line2 { get; init; }

    public required string City { get; init; }

    /// <summary>State code (e.g. <c>SP</c>).</summary>
    public required string State { get; init; }

    /// <summary>Postal code (CEP). Digits or formatted; providers vary.</summary>
    public required string ZipCode { get; init; }

    /// <summary>ISO 3166-1 alpha-2 country code. Defaults to <c>BR</c>.</summary>
    public string Country { get; init; } = "BR";

    /// <summary>The street in <see cref="Line1"/>: all of it when the line has no separator.</summary>
    public string Street => AddressLine.Read(Line1).Street;

    /// <summary>
    /// The number in <see cref="Line1"/>, <c>S/N</c> when the line says there is none, or null when it does not say.
    /// </summary>
    public string? Number => AddressLine.Read(Line1).Number;

    /// <summary><see cref="Number"/>, or <c>S/N</c> without one, for a gateway that requires a number.</summary>
    public string NumberOrNone => Number ?? AddressLine.NoNumber;

    /// <summary>The neighborhood in <see cref="Line1"/>, or null when the line has none.</summary>
    public string? Neighborhood => AddressLine.Read(Line1).Neighborhood;
}
