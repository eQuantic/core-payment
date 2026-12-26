using System.Text.Json;
using System.Text.Json.Nodes;

namespace eQuantic.Payment.Tests.Fakes;

/// <summary>
/// An answer a gateway's reference shows, kept in <c>Answers/&lt;gateway&gt;/&lt;name&gt;.json</c> beside the page it was
/// copied from. A test that needs another value says which with <see cref="With"/>, instead of a body written by hand.
/// </summary>
public sealed record DocumentedAnswer(string Page, int Status, string Call, string Body)
{
    private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "Answers");

    /// <summary>Every answer there is, as <c>gateway/name</c>.</summary>
    public static IEnumerable<string> Names() => Directory
        .EnumerateFiles(Folder, "*.json", SearchOption.AllDirectories)
        .Select(file => Path.ChangeExtension(Path.GetRelativePath(Folder, file), null).Replace('\\', '/'))
        .Order(StringComparer.Ordinal);

    public static DocumentedAnswer Read(string name)
    {
        var file = JsonNode.Parse(File.ReadAllText(Path.Combine(Folder, $"{name}.json")))!;
        return new DocumentedAnswer(
            (string)file["page"]!,
            (int)file["status"]!,
            (string)file["call"]!,
            file["body"]!.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>A refusal in no gateway's own words, for a test about what becomes of any refusal.</summary>
    public static DocumentedAnswer Refusal(int status) => new("none", status, "any", "{}");

    /// <summary>The same answer with <paramref name="value"/> at <paramref name="path"/>, such as <c>charges[0].status</c>.</summary>
    public DocumentedAnswer With(string path, JsonNode? value)
    {
        var body = JsonNode.Parse(Body)!;
        var steps = path.Replace("[", ".[").Split('.', StringSplitOptions.RemoveEmptyEntries);
        var at = steps[..^1].Aggregate(body, (node, step) => Step(node, step) ?? throw new ArgumentException($"There is no '{step}' of '{path}' in {Page}."));
        if (steps[^1].StartsWith('['))
        {
            at.AsArray()[int.Parse(steps[^1].Trim('[', ']'))] = value;
        }
        else
        {
            at[steps[^1]] = value;
        }

        return this with { Body = body.ToJsonString() };
    }

    /// <summary>The part of the answer at <paramref name="path"/>, which another call of the gateway answers alone.</summary>
    public DocumentedAnswer Part(string path)
        => this with
        {
            Body = path.Replace("[", ".[").Split('.', StringSplitOptions.RemoveEmptyEntries)
                .Aggregate(JsonNode.Parse(Body)!, (node, step) => Step(node, step)!)
                .ToJsonString(),
        };

    private static JsonNode? Step(JsonNode node, string step) => step.StartsWith('[') ? node[int.Parse(step.Trim('[', ']'))] : node[step];
}
