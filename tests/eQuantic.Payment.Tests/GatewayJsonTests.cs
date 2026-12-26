using System.Text.Json;
using eQuantic.Payment.Http;
using Xunit;

namespace eQuantic.Payment.Tests;

/// <summary>A charge the gateway created is never lost over how one field of its answer was written.</summary>
public class GatewayJsonTests
{
    private static readonly JsonSerializerOptions Options = GatewayJson.Options(JsonNamingPolicy.SnakeCaseLower);

    [Theory]
    [InlineData("\"5682\"", "5682")]
    [InlineData("5682", "5682")]
    [InlineData("12.50", "12.50")]
    [InlineData("true", "true")]
    [InlineData("false", "false")]
    [InlineData("null", null)]
    [InlineData("{\"id\":1}", "{\"id\":1}")]
    [InlineData("[1,2]", "[1,2]")]
    public void Text_is_read_from_whatever_was_written(string json, string? expected)
        => Assert.Equal(expected, Read($$"""{ "last_digits": {{json}} }""").LastDigits);

    [Theory]
    [InlineData("\"\"")]
    [InlineData("\" \"")]
    [InlineData("null")]
    public void An_empty_date_is_no_date(string json) => Assert.Null(Read($$"""{ "expires_at": {{json}} }""").ExpiresAt);

    [Fact]
    public void A_date_is_read_with_its_offset()
        => Assert.Equal(new DateTimeOffset(2026, 12, 29, 23, 59, 59, TimeSpan.FromHours(-3)), Read("""{ "expires_at": "2026-12-29T23:59:59-03:00" }""").ExpiresAt);

    [Fact]
    public void A_date_is_written_as_before_and_what_is_missing_is_left_out()
    {
        Assert.Equal("""{"expires_at":"2026-12-29T00:00:00+00:00"}""", JsonSerializer.Serialize(new Answer { ExpiresAt = new DateTimeOffset(2026, 12, 29, 0, 0, 0, TimeSpan.Zero) }, Options));
        Assert.Equal("{}", JsonSerializer.Serialize(new Answer(), Options));
    }

    [Fact]
    public void Metadata_keeps_every_value_as_text()
    {
        var metadata = Read("""{ "metadata": { "text": "a", "number": 12.50, "yes": true, "object": { "id": 1 }, "list": [1, "b"], "nothing": null } }""").Metadata!;

        Assert.Equal("a", metadata["text"]);
        Assert.Equal("12.50", metadata["number"]);
        Assert.Equal("true", metadata["yes"]);
        Assert.Equal("{ \"id\": 1 }", metadata["object"]);
        Assert.Equal("[1, \"b\"]", metadata["list"]);
        Assert.False(metadata.ContainsKey("nothing"));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("\"\"")]
    public void Metadata_that_is_not_an_object_is_none(string json) => Assert.Null(Read($$"""{ "metadata": {{json}} }""").Metadata);

    [Fact]
    public void Metadata_is_written_as_an_object()
        => Assert.Equal("""{"metadata":{"order":"9"}}""", JsonSerializer.Serialize(new Answer { Metadata = new() { ["order"] = "9" } }, Options));

    [Fact]
    public void Any_dictionary_with_text_keys_is_read_and_written()
    {
        const string json = """{"visa":1,"master":2}""";

        var read = JsonSerializer.Deserialize<IReadOnlyDictionary<string, int>>(json, Options)!;

        Assert.Equal(2, read["master"]);
        Assert.Equal(json, JsonSerializer.Serialize(read, Options));
    }

    private static Answer Read(string json) => JsonSerializer.Deserialize<Answer>(json, Options)!;

    private sealed class Answer
    {
        public string? LastDigits { get; set; }

        public DateTimeOffset? ExpiresAt { get; set; }

        public Dictionary<string, string>? Metadata { get; set; }
    }
}
