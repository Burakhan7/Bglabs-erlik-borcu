using ErlikBorcu.ContentBuilder;

namespace ErlikBorcu.ContentBuilder.Tests;

public class CsvTests
{
    [Fact]
    public void Parse_HandlesQuotesEscapedQuotesAndLineBreaks_AndKeepsStartLine()
    {
        var records = Csv.Parse("\uFEFFid,metin\r\na,\"bir, \"\"iki\"\"\nüç\"\nb,son\n");

        Assert.Equal(3, records.Count);
        Assert.Equal(new[] { "a", "bir, \"iki\"\nüç" }, records[1].Fields);
        Assert.Equal(2, records[1].Line);
        Assert.Equal(4, records[2].Line);
    }

    [Fact]
    public void Parse_UnclosedQuote_Throws()
    {
        Assert.Throws<FormatException>(() => Csv.Parse("id,metin\na,\"açık kaldı\n"));
    }
}
