using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace eQuantic.Payment.DependencyInjection;

/// <summary>
/// The settings of one gateway, or of one of its versions, as its package reads them from the configuration: each
/// setting has the name of the option it fills.
/// <para>
/// Reading never throws. A setting that is not there, or cannot be used, comes back empty, and the application stops at
/// startup with every error at once, each naming its setting by its full path. No error repeats a value, which may be a
/// credential in the wrong place. A setting nobody read is one the gateway does not have, which is an error too, so read
/// every one of them whatever the others say.
/// </para>
/// </summary>
public sealed class ProviderSettings
{
    private const string VersionSetting = "Version";

    private readonly IConfigurationSection _section;
    private readonly List<string> _names = [];
    private readonly List<string> _missing = [];
    private readonly List<string> _refusals = [];
    private readonly HashSet<string> _refused = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<ProviderSettings> _sections = [];
    private string? _credential;
    private bool _hasCredentials;

    internal ProviderSettings(IConfigurationSection section) => _section = section;

    /// <summary>Where these settings are in the configuration, <c>eQuanticPayment:Stripe</c> for one.</summary>
    public string Path => _section.Path;

    /// <summary>
    /// A credential the gateway cannot work without. With none of its credentials given the gateway is left out, and
    /// with only some of them the application does not start.
    /// </summary>
    /// <param name="name">The option's name.</param>
    /// <returns>The credential, or an empty text when it is not there.</returns>
    public string Credential(string name)
    {
        var value = OptionalCredential(name);
        if (value is null)
        {
            Missing(name);
        }

        return value ?? string.Empty;
    }

    /// <summary>
    /// A credential the gateway works without. Given alone, it still says that the application means to use the gateway,
    /// so what the gateway requires has to be there.
    /// </summary>
    /// <param name="name">The option's name.</param>
    /// <param name="trim">False for a text whose first or last character may be a space, as a password's.</param>
    /// <returns>The credential, or null when it is not there.</returns>
    public string? OptionalCredential(string name, bool trim = true)
    {
        var value = Read(name, trim);
        _credential ??= name;
        _hasCredentials |= value is not null || IsRefused(name);
        return value;
    }

    /// <summary>
    /// An option the gateway requires that is no credential, such as the account to charge on. It does not say by itself
    /// that the application means to use the gateway.
    /// </summary>
    /// <param name="name">The option's name.</param>
    /// <returns>The text, or an empty one when it is not there.</returns>
    public string Required(string name)
    {
        var value = Text(name);
        if (value is null)
        {
            Missing(name);
        }

        return value ?? string.Empty;
    }

    /// <summary>An option the gateway works without.</summary>
    /// <param name="name">The option's name.</param>
    /// <returns>The text, or null when it is not there.</returns>
    public string? Text(string name) => Read(name);

    /// <summary>
    /// The version of the gateway's API, as the answers name it after the <c>@</c>. The enumeration's own names are not
    /// taken.
    /// </summary>
    /// <param name="text">How the answers name each version.</param>
    /// <param name="absent">The version with no setting.</param>
    public TVersion Version<TVersion>(Func<TVersion, string> text, TVersion absent)
        where TVersion : struct, Enum
    {
        ArgumentNullException.ThrowIfNull(text);

        if (Read(VersionSetting) is not { } value)
        {
            return absent;
        }

        foreach (var version in Enum.GetValues<TVersion>())
        {
            if (string.Equals(text(version), value, StringComparison.OrdinalIgnoreCase))
            {
                return version;
            }
        }

        Refuse(VersionSetting, $"takes one of: {string.Join(", ", Enum.GetValues<TVersion>().Select(text))}.");
        return absent;
    }

    /// <summary>
    /// The address of an API, which its paths are added to: an absolute <c>http</c> or <c>https</c> one, with or without
    /// its last <c>/</c>.
    /// </summary>
    /// <param name="name">The option's name.</param>
    /// <returns>The address, always with its last <c>/</c>, or null when it is not there.</returns>
    public string? Address(string name)
    {
        if (Read(name) is not { } value)
        {
            return null;
        }

        if (Uri.TryCreate(value, UriKind.Absolute, out var address)
            && (address.Scheme == Uri.UriSchemeHttps || address.Scheme == Uri.UriSchemeHttp)
            && address.Query.Length == 0
            && address.Fragment.Length == 0)
        {
            return value.EndsWith('/') ? value : $"{value}/";
        }

        Refuse(name, "takes an absolute web address, such as 'https://api.example.com/v1/'.");
        return null;
    }

    /// <summary>An option that is on or off.</summary>
    /// <param name="name">The option's name.</param>
    /// <param name="absent">What it is with no setting.</param>
    public bool Flag(string name, bool absent = false)
    {
        if (Read(name) is not { } value)
        {
            return absent;
        }

        if (bool.TryParse(value, out var flag))
        {
            return flag;
        }

        Refuse(name, "takes 'true' or 'false'.");
        return absent;
    }

    /// <summary>
    /// A length of time, as <c>hh:mm:ss</c>. The three parts have to be there: .NET reads <c>5</c> as five days, and
    /// <c>5:00</c> as five hours.
    /// </summary>
    /// <param name="name">The option's name.</param>
    /// <param name="absent">What it is with no setting.</param>
    public TimeSpan Duration(string name, TimeSpan absent)
    {
        if (Read(name) is not { } value)
        {
            return absent;
        }

        if (value.Count(character => character == ':') == 2
            && TimeSpan.TryParseExact(value, "c", CultureInfo.InvariantCulture, out var duration)
            && duration >= TimeSpan.Zero)
        {
            return duration;
        }

        Refuse(name, "takes a length of time as hours, minutes and seconds, 'hh:mm:ss'.");
        return absent;
    }

    /// <summary>An option with settings of its own. Its credentials count as the gateway's.</summary>
    /// <param name="name">The option's name.</param>
    public ProviderSettings Section(string name)
    {
        Named(name);
        var section = new ProviderSettings(_section.GetSection(name));
        _sections.Add(section);
        if (section.IsText)
        {
            // The section says so itself, so this only keeps it from being reported as missing too.
            _refused.Add(name);
        }

        return section;
    }

    /// <summary>Notes that a setting the gateway requires is not there, for one that the other methods do not read.</summary>
    /// <param name="name">The option's name.</param>
    public void Missing(string name)
    {
        if (!IsRefused(name))
        {
            _missing.Add(PathOf(name));
        }
    }

    /// <summary>
    /// Notes that a setting is there and cannot be used, for a rule that the other methods do not have.
    /// </summary>
    /// <param name="name">The option's name.</param>
    /// <param name="reason">
    /// What follows the setting's path in the error: <c>takes the number of an account.</c> Never the value, nor a part
    /// of it.
    /// </param>
    public void Refuse(string name, string reason)
    {
        _refused.Add(name);
        _refusals.Add($"'{PathOf(name)}' {reason}");
    }

    /// <summary>Whether a setting is there and was refused, so that nothing is concluded from the value it came back with.</summary>
    /// <param name="name">The option's name.</param>
    public bool IsRefused(string name) => _refused.Contains(name);

    /// <summary>Whether a setting, or a section, says anything. A blank one is one that is not there.</summary>
    internal static bool IsGiven(IConfigurationSection setting)
        => !string.IsNullOrWhiteSpace(setting.Value) || setting.GetChildren().Any(IsGiven);

    internal bool HasCredentials => _hasCredentials || _sections.Any(section => section.HasCredentials);

    /// <summary>Whether the version these settings came back with is the one the configuration asks for.</summary>
    internal bool HasVersion => !IsRefused(VersionSetting);

    /// <summary>All that is wrong with the settings, once the gateway has read the ones it has.</summary>
    internal IReadOnlyList<string> Errors()
    {
        var errors = Refusals().ToList();
        var missing = Missing().ToArray();
        if (HasCredentials && missing.Length > 0)
        {
            errors.Add(
                $"'{Path}' has part of what the gateway needs and lacks {string.Join(", ", missing.Select(path => $"'{path}'"))}. " +
                "Add what is missing, or remove the credentials to leave the gateway out.");
        }

        return errors;
    }

    private bool IsText => !string.IsNullOrWhiteSpace(_section.Value);

    private IEnumerable<string> Missing() => _missing.Concat(_sections.SelectMany(section => section.Missing()));

    private IEnumerable<string> Refusals()
    {
        if (IsText)
        {
            var example = (_credential ?? _names.FirstOrDefault()) is { } name ? $", such as '{PathOf(name)}'," : string.Empty;
            return [$"'{Path}' takes settings of its own{example} and not a text."];
        }

        var unknown = _section.GetChildren()
            .Where(setting => IsGiven(setting) && !_names.Contains(setting.Key, StringComparer.OrdinalIgnoreCase))
            .Select(setting => $"'{setting.Path}' is not a setting of '{Path}', which takes {string.Join(", ", _names)}.");
        return unknown.Concat(_refusals).Concat(_sections.SelectMany(section => section.Refusals()));
    }

    private string? Read(string name, bool trim = true)
    {
        Named(name);
        var setting = _section.GetSection(name);
        if (setting.GetChildren().Any(IsGiven))
        {
            Refuse(name, "takes a text, and not settings of its own.");
            return null;
        }

        return string.IsNullOrWhiteSpace(setting.Value) ? null : trim ? setting.Value.Trim() : setting.Value;
    }

    private void Named(string name)
    {
        if (!_names.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            _names.Add(name);
        }
    }

    private string PathOf(string name) => ConfigurationPath.Combine(Path, name);
}
