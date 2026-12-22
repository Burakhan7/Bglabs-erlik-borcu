using ErlikBorcu.Core.Content;

namespace ErlikBorcu.Core.Tests;

public class JsonReaderTests
{
    [Fact]
    public void ParsesObjectsArraysStringsIntegersAndLiterals()
    {
        var v = JsonReader.Parse("\uFEFF { \"a\": [1, -2, 0, true, false, null], \"b\": {\"c\": \"d\"} } ");
        Assert.Equal(JsonKind.Object, v.Kind);
        Assert.Equal(new[] { "a", "b" }, v.Members!.Select(m => m.Key));
        Assert.True(v.TryGet("a", out var a));
        Assert.Equal(new[] { JsonKind.Integer, JsonKind.Integer, JsonKind.Integer, JsonKind.True, JsonKind.False, JsonKind.Null },
            a.Items!.Select(i => i.Kind));
        Assert.Equal(new[] { 1L, -2L, 0L }, a.Items!.Take(3).Select(i => i.Integer));
        Assert.True(v.TryGet("b", out var b));
        Assert.True(b.TryGet("c", out var c));
        Assert.Equal("d", c.Text);
        Assert.False(v.TryGet("z", out _));
    }

    [Theory]
    [InlineData("\"a\\\"b\"", "a\"b")]
    [InlineData("\"\\\\ \\/ \\b \\f \\n \\r \\t\"", "\\ / \b \f \n \r \t")]
    [InlineData("\"\\u00e7\\u011F\"", "çğ")]
    [InlineData("\"çğış’\"", "çğış’")]
    [InlineData("\"\\ud83d\\ude00\"", "\U0001F600")]
    public void ParsesStringEscapes(string json, string expected)
    {
        Assert.Equal(expected, JsonReader.Parse(json).Text);
    }

    [Theory]
    [InlineData("9223372036854775807", long.MaxValue)]
    [InlineData("-9223372036854775808", long.MinValue)]
    [InlineData("-0", 0L)]
    public void ParsesIntegersAtTheEdges(string json, long expected)
    {
        Assert.Equal(expected, JsonReader.Parse(json).Integer);
    }

    [Theory]
    [InlineData("1.5", "kesirli")]
    [InlineData("1e3", "kesirli")]
    [InlineData("9223372036854775808", "64 bite")]
    [InlineData("-9223372036854775809", "64 bite")]
    [InlineData("01", "baştaki sıfır")]
    [InlineData("{\"a\":1,\"a\":2}", "yinelenen anahtar")]
    [InlineData("[1,]", "beklenmeyen karakter")]
    [InlineData("{\"a\" 1}", "':' bekleniyordu")]
    [InlineData("\"abc", "kapanmamış")]
    [InlineData("\"a\nb\"", "denetim karakteri")]
    [InlineData("\"\\x\"", "geçersiz kaçış")]
    [InlineData("\"\\ud83d\"", "vekil")]
    [InlineData("\"\\ude00\"", "vekil")]
    [InlineData("tru", "beklenmeyen karakter")]
    [InlineData("{} {}", "fazladan içerik")]
    [InlineData("", "dosya sonu")]
    public void RejectsInvalidJson(string json, string message)
    {
        var e = Assert.Throws<ContentPackException>(() => JsonReader.Parse(json));
        Assert.Contains(message, e.Message);
    }

    [Fact]
    public void ReportsLineAndColumn()
    {
        var e = Assert.Throws<ContentPackException>(() => JsonReader.Parse("{\n  \"a\": 1,\n  \"b\": x\n}"));
        Assert.StartsWith("JSON 3:8:", e.Message);
    }

    [Fact]
    public void LimitsNestingDepth()
    {
        Assert.Equal(JsonKind.Array, JsonReader.Parse(new string('[', 60) + new string(']', 60)).Kind);
        Assert.Contains("çok derin", Assert.Throws<ContentPackException>(() =>
            JsonReader.Parse(new string('[', 100) + new string(']', 100))).Message);
    }
}
