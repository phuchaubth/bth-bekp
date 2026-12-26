using Consent.Application.Chat;

namespace Consent.Application.Tests;

/// <summary>So chữ khi tìm tin nhắn (quyết định 154).</summary>
public sealed class ChatTextSearchTests
{
    [Theory]
    [InlineData("ĐÃ NHẬN máy số 5", "da nhan may so 5")]
    [InlineData("ượng Ỗ ỹ ß", "uong o y ß")]
    [InlineData("Gấu 🐻 ổn", "gau 🐻 on")]
    public void Fold_OneCharacterEach(string text, string folded)
    {
        var composed = ChatTextSearch.Compose(text);
        Assert.Equal(folded, ChatTextSearch.Fold(composed));
        Assert.Equal(composed.Length, ChatTextSearch.Fold(composed).Length);
    }

    [Fact]
    public void Compose_DecomposedMatches_BrokenEmojiKept()
    {
        Assert.Equal("Đã nhận", ChatTextSearch.Compose("Đa\u0303 nhâ\u0323n"));
        Assert.Equal("a\ud83d", ChatTextSearch.Compose("a\ud83d"));
        Assert.Equal("a\ud83d", ChatTextSearch.Fold("A\ud83d"));
    }
}
