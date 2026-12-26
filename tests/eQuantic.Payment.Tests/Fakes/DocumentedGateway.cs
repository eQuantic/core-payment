using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace eQuantic.Payment.Tests.Fakes;

/// <summary>A request that reached a <see cref="DocumentedGateway"/>.</summary>
public sealed record SentRequest(string Method, string Path, string Query, string? Body)
{
    /// <summary>The host it was sent to, with its scheme and its port.</summary>
    public string Host { get; init; } = string.Empty;

    /// <summary>The headers it was sent with, by name in any case.</summary>
    public IReadOnlyDictionary<string, string> Headers { get; init; } = new Dictionary<string, string>();

    /// <summary>
    /// What the body carries at <paramref name="path"/>, such as <c>charges[0].amount.value</c>: a text as it is, anything
    /// else as its JSON, and null when it is not there.
    /// </summary>
    public string? At(string path)
    {
        var node = JsonNode.Parse(Body ?? "null");
        foreach (var step in path.Replace("[", ".[").Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            node = step.StartsWith('[')
                ? node is JsonArray list && int.Parse(step.Trim('[', ']')) is var index && index < list.Count ? list[index] : null
                : node is JsonObject fields && fields.TryGetPropertyValue(step, out var field) ? field : null;
        }

        return node is JsonValue value && value.TryGetValue<string>(out var text) ? text : node?.ToJsonString(Plain);
    }

    // Accents and quotes as they read, not escaped.
    private static readonly JsonSerializerOptions Plain = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
}

/// <summary>
/// A gateway that answers only the endpoints it was given, with what its reference shows for each. A call to any other
/// is an error that says which, so a test proves the endpoint and the verb along with the body.
/// </summary>
public sealed class DocumentedGateway : HttpMessageHandler
{
    private const string Anywhere = "**";

    private readonly List<(string Method, string Path, Queue<DocumentedAnswer> Answers)> _endpoints = [];

    /// <summary>Every request sent, in order.</summary>
    public List<SentRequest> Sent { get; } = [];

    /// <summary>
    /// Answers <paramref name="method"/> <paramref name="path"/> with <paramref name="answers"/>, in order, the last one
    /// for every call after. A <c>*</c> in the path stands for one segment.
    /// </summary>
    public DocumentedGateway On(string method, string path, params DocumentedAnswer[] answers)
    {
        _endpoints.Add((method, path, new Queue<DocumentedAnswer>(answers)));
        return this;
    }

    /// <summary>Answers <paramref name="method"/> at any address, for a test about reading an answer and not about asking for it.</summary>
    public DocumentedGateway OnAnything(string method, DocumentedAnswer answer) => On(method, Anywhere, answer);

    /// <summary>The last request sent.</summary>
    public SentRequest Last => Sent[^1];

    public HttpClient Client(string baseUrl) => new(this, disposeHandler: false) { BaseAddress = new Uri(baseUrl) };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri!;
        var sent = new SentRequest(
            request.Method.Method,
            uri.AbsolutePath,
            uri.Query,
            request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken))
        {
            Host = uri.GetLeftPart(UriPartial.Authority),
            Headers = request.Headers.ToDictionary(header => header.Key, header => string.Join(", ", header.Value), StringComparer.OrdinalIgnoreCase),
        };
        Sent.Add(sent);

        var answers = _endpoints.FirstOrDefault(endpoint => endpoint.Method == sent.Method && Matches(endpoint.Path, sent.Path)).Answers
            ?? throw new InvalidOperationException($"The reference has no answer to {sent.Method} {sent.Path}.");
        var answer = answers.Count > 1 ? answers.Dequeue() : answers.Peek();
        return new HttpResponseMessage((HttpStatusCode)answer.Status) { Content = new StringContent(answer.Body, Encoding.UTF8, "application/json") };
    }

    private static bool Matches(string pattern, string path)
    {
        if (pattern == Anywhere)
        {
            return true;
        }

        var expected = pattern.Split('/');
        var actual = path.Split('/');
        return expected.Length == actual.Length && expected.Zip(actual).All(pair => pair.First == "*" || pair.First == pair.Second);
    }
}
