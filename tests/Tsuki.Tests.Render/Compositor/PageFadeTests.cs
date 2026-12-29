using Tsuki.Engine.Contracts;
using Tsuki.Render.Compositor;
using Tsuki.Render.Gl;
using Tsuki.Render.Textures;
using Tsuki.Tests.Render.Smoke;

namespace Tsuki.Tests.Render.Compositor;

[Collection(SdlCollection.Name)]
public sealed class PageFadeTests
{
    [Theory]
    [InlineData(GlslDialect.Glsl330Core, BackdropBlit.Bounds)]
    [InlineData(GlslDialect.GlslEs300, BackdropBlit.Full)]
    public void TheCompletedPageFadesOnceWithoutAffectingTheIconOrOverlay(GlslDialect dialect, BackdropBlit blit)
    {
        using var context = GlContext.CreateHidden();
        using var gpu = new GpuCompositor(context.Device.Gl, 32, 16, dialect) { Blit = blit };
        using var cache = new TextureCache(gpu.Gl);
        var run = new DisplayListExecutor(gpu, cache);
        var font = TextureRef.ForGlyphPage(Language.Zc, 1);
        cache.Upload(font, 1, 1, new byte[] { 255, 255, 255, 255 });

        DrawCmd Ink(float x0, float y0, float x1, float y1, uint rgba, byte? opacity) =>
            Quads.Textured(font, x0, y0, x1, y1, 0, 0, 1, 1, rgba, DrawEffect.Normal) with { PageOpacity = opacity };

        byte[] Draw(byte opacity)
        {
            gpu.Clear(0, 249, 251, 246, 190);
            var list = new DisplayList();
            list.Reset(1);
            // Shadow, black outline, opaque white centre and a partially revealed coloured glyph.
            list.Add(Ink(-1.5f, 2, 12, 15, Quads.Rgba(0, 0, 0, 168), opacity));
            list.Add(Ink(0, 1, 11, 14, Quads.Rgba(0, 0, 0, 255), opacity));
            list.Add(Ink(2, 3, 9, 12, Quads.White(255), opacity));
            list.Add(Ink(8, 6, 16, 12, Quads.Rgba(211, 107, 82, 126), opacity));
            list.Add(Ink(12, 1, 18, 3, Quads.Rgba(9, 30, 80, 255), null));
            list.Add(Quads.OverlaysBegin());
            list.Add(Quads.Fill(2, 2, 8, 8, Quads.Rgba(178, 32, 11, 255), DrawEffect.Normal));
            list.Seal();
            ExecuteStats stats = run.Execute(list);
            Assert.Equal(0, stats.MissingTextures);
            if (opacity is 0 or 255)
            {
                Assert.Equal(0, stats.Blits);
            }

            Assert.Equal(178, gpu.Read(gpu.Frame)[(4 * 32 + 4) * 4]);
            return gpu.Read(gpu.Picture);
        }

        byte[] none = Draw(0), all = Draw(255);
        const int edge = (4 * 32 + 1) * 4, centre = (4 * 32 + 4) * 4;
        Assert.Equal(249, none[edge]);
        Assert.Equal(0, all[edge]);
        Assert.Equal(255, all[centre]);
        for (int opacity = 1; opacity < 255; opacity++)
        {
            byte[] faded = Draw((byte)opacity);
            Assert.Equal(9, faded[(2 * 32 + 13) * 4]);
            for (int i = 0; i < faded.Length; i++)
            {
                int expected = (none[i] * (255 - opacity) + all[i] * opacity + 127) / 255;
                Assert.Equal(expected, faded[i]);
            }
        }

        Assert.Null(context.Device.TakeError());
    }
}
