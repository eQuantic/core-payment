namespace eQuantic.Payment.Models.Requests;

/// <summary>
/// An optional text of a request. A form or a DTO left blank is a value not given, on every gateway: none gets an empty
/// id, and no blank hides what was filled in beside it.
/// </summary>
internal static class OptionalText
{
    /// <summary><paramref name="text"/>, or null when it is blank.</summary>
    public static string? OrNull(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;
}
