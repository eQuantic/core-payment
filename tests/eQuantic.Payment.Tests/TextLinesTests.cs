using eQuantic.Payment.Abstractions;
using Xunit;

namespace eQuantic.Payment.Tests;

public class TextLinesTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void No_text_is_no_lines(string? text) => Assert.Empty(TextLines.Wrap(text, 75, 2));

    [Fact]
    public void Text_that_fits_keeps_its_own_lines()
        => Assert.Equal(["Pay by the due date.", "Do not deposit."], TextLines.Wrap("Pay by the due date.\nDo not deposit.\n", 75, 2));

    [Fact]
    public void A_long_line_breaks_between_words()
        => Assert.Equal(["Do not take it", "after the date"], TextLines.Wrap("Do not take it after the date", 15, 2));

    [Fact]
    public void A_word_longer_than_a_line_is_cut()
        => Assert.Equal(["abcde", "fgh"], TextLines.Wrap("abcdefgh", 5, 2));

    [Fact]
    public void What_breaking_between_words_would_leave_out_is_kept_by_filling_the_lines()
        => Assert.Equal(["aaa bbb cc", "c ddd eee"], TextLines.Wrap("aaa bbb ccc ddd eee", 10, 2));

    [Fact]
    public void Only_what_no_line_has_room_for_is_left_out()
    {
        var lines = TextLines.Wrap(new string('a', 200), 75, 2);

        Assert.Equal([75, 75], lines.Select(line => line.Length));
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(-1, 2)]
    [InlineData(75, -1)]
    public void Lines_with_no_room_are_an_error_and_never_an_endless_loop(int width, int count)
        => Assert.Throws<ArgumentOutOfRangeException>(() => TextLines.Wrap("Pay by the due date.", width, count));
}
