using Tsuki.Engine.Text;

namespace Tsuki.Tests.Synthetic.Text;

/// <summary>
/// The alpha of the nested page text list 0x1E (text_vertical_scale.md 2.1 and 2.2): the HUD's alpha word (VA 0x554F1..0x555B9) and the per-vertex arithmetic of the
/// list executor (VA 0xDA9BF..0xDAA11). On the PS4 this is the only way the window fade and the text fade reach the page text as a whole.
/// </summary>
public sealed class PageListAlphaTests
{
    [Theory]
    [InlineData(1f, 1f, 256)] // nothing fades: above 255 the list is drawn as it is
    [InlineData(0.75f, 1f, 128)]
    [InlineData(0.5f, 1f, 0)] // the text is gone at the middle of the text fade
    [InlineData(0.25f, 1f, 0)]
    [InlineData(0f, 1f, 0)]
    [InlineData(1f, 0.5f, 128)]
    [InlineData(1f, 0.06f, 15)] // the first frame of an opening window: trunc(256 x 0.06f)
    [InlineData(0.75f, 0.5f, 64)]
    [InlineData(1f, 0f, 0)]
    public void OnStoryPagesTheWordIsTwiceTheTextFadeAboveHalfTimesTheWindowFade(float textFade, float windowFade, int word)
    {
        Assert.Equal(word, MessageWindow.PageListAlpha(storyPage: true, textFade, windowFade));
    }

    [Theory]
    [InlineData(1f, 1f, 256)]
    [InlineData(0f, 1f, 256)] // F822 != 1 (VA 0x55565): the text fade is not part of the word
    [InlineData(0.6f, 0.5f, 128)]
    [InlineData(1f, 0f, 0)]
    public void OutsideStoryPagesTheWordIsTheWindowFadeAlone(float textFade, float windowFade, int word)
    {
        Assert.Equal(word, MessageWindow.PageListAlpha(storyPage: false, textFade, windowFade));
    }

    [Theory]
    [InlineData(0xFF000000u, 256, 0xFF000000u)] // above 255: unchanged
    [InlineData(0xFF123456u, 300, 0xFF123456u)]
    [InlineData(0xFF123456u, 255, 0xFE123456u)] // 255 already takes the alpha path: (255 x 255) >> 8 = 254
    [InlineData(0xFFF8F8F8u, 128, 0x7FF8F8F8u)]
    [InlineData(0xA8000000u, 128, 0x54000000u)] // the shadow's 168
    [InlineData(0x80FFFFFFu, 64, 0x20FFFFFFu)]
    [InlineData(0xFFFFFFFFu, 1, 0x00FFFFFFu)]
    [InlineData(0xFFFFFFFFu, 0, 0x00FFFFFFu)]
    [InlineData(0xFFFFFFFFu, -5, 0x00FFFFFFu)]
    public void TheListExecutorScalesOnlyTheAlphaByteAndTruncates(uint rgba, int word, uint expected)
    {
        Assert.Equal(expected, MessageWindow.NestedAlpha(rgba, word));
    }
}
