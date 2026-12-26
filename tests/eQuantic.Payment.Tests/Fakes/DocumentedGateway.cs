using System.Net;
using System.Text;
using System.Text.Json;

namespace eQuantic.Payment.Tests.Fakes;

/// <summary>A request that reached a <see cref="DocumentedGateway"/>.</summary>
public sealed record SentRequest(string Method, string Path, string Query, string? Body)
{
    /// <summary>The JSON sent, to look at field by field.</summary>
    public JsonElement Json => JsonDocument.Parse(Body ?? "null").RootElement;
}

/// <summary>
/// A gateway that answers only the endpoints it was given, with what its reference shows for each. A call to any other
/// is an error that says which, so a test proves the endpoint and the verb along with the body.
/// </summary>
public sealed class DocumentedGateway : HttpMessageHandler
{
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

    public HttpClient Client(string baseUrl) => new(this, disposeHandler: false) { BaseAddress = new Uri(baseUrl) };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri!;
        var sent = new SentRequest(
            request.Method.Method,
            uri.AbsolutePath,
            uri.Query,
            request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken));
        Sent.Add(sent);

        var answers = _endpoints.FirstOrDefault(endpoint => endpoint.Method == sent.Method && Matches(endpoint.Path, sent.Path)).Answers
            ?? throw new InvalidOperationException($"The reference has no answer to {sent.Method} {sent.Path}.");
        var answer = answers.Count > 1 ? answers.Dequeue() : answers.Peek();
        return new HttpResponseMessage((HttpStatusCode)answer.Status) { Content = new StringContent(answer.Body, Encoding.UTF8, "application/json") };
    }

    private static bool Matches(string pattern, string path)
    {
        var expected = pattern.Split('/');
        var actual = path.Split('/');
        return expected.Length == actual.Length && expected.Zip(actual).All(pair => pair.First == "*" || pair.First == pair.Second);
    }
}
