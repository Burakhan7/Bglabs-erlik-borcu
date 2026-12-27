using System.Security.Cryptography;
using System.Text;
using ErlikBorcu.Core.Hashing;

namespace ErlikBorcu.Core.Tests;

public class Sha256Tests
{
    [Theory]
    [InlineData("", "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855")]
    [InlineData("abc", "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad")]
    [InlineData("abcdbcdecdefdefgefghfghighijhijkijkljklmklmnlmnomnopnopq", "248d6a61d20638b8e5c026930c3e6039a33ce45964ff2167f6ecedd419db06c1")]
    public void KnownVectors(string text, string hex) => Assert.Equal(hex, Sha256.HexOf(text));

    [Fact]
    public void MatchesThePlatformImplementation_ForEveryLengthAcrossBlockBoundaries()
    {
        var rng = new Random.XorShift128Plus(7);
        for (var length = 0; length < 300; length++)
        {
            var data = new byte[length];
            for (var i = 0; i < length; i++)
            {
                data[i] = (byte)rng.NextInt(256);
            }

            Assert.Equal(SHA256.HashData(data), Sha256.Hash(data));
        }

        Assert.Equal(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("Goldblack’s Oath Ring"))).ToLowerInvariant(),
            Sha256.HexOf("Goldblack’s Oath Ring"));
    }
}
