using Tsuki.Engine.Contracts;
using Tsuki.Engine.Game;

namespace Tsuki.Tests.Synthetic.Game;

/// <summary>
/// The page text and F1103 (package K15). The PS4's HUD draws the current message only while F1103 is 0 (VA 0x54BD8) and the earlier ones through a loop that also needs
/// F1103 == 0 (VA 0x550F7 / 0x551D9). F1103 is set by <c>_CLO2</c> / <c>_CLO3</c>, by a story movie (<c>_TOMP</c>), by a layer change that hides the text and by the prompts, and
/// cleared by the next message; the last message of a scene used to stay over the ending movie. A list choice does not set it: the question stays above the lines.
/// </summary>
public sealed class PageVisibilityTests
{
    private const string Page = "_WKST(F822,eq,1);_WKAD(F823,1);_WNTY(0);";

    private static GameHost Start(string script, out GameRig rig)
    {
        rig = new GameRig().Line(1, "abcdefghijklmnopqrst").Line(2, "left").Line(3, "right").Line(43960, "1. ").Line(43961, "2. ").Script(script);
        GameHost host = rig.Build();
        host.NewGame(100);
        host.Wait.WindowAlpha = 1f;
        host.Wait.WindowTarget = 1;
        return host;
    }

    private static int Glyphs(GameHost host)
    {
        var list = new DisplayList(2048);
        list.Reset(host.Frame);
        host.Step(default, list);
        int n = 0;
        foreach (DrawCmd c in list.Commands)
        {
            if (c.Texture.Kind == TextureKind.GlyphPage)
            {
                n++;
            }
        }

        return n;
    }

    /// <summary>
    /// The alpha word the HUD gives the nested page text list 0x1E (VA 0x55540..0x555B9): trunc(256 x 2 max(0, T - 0.5) x window fade), in float32 and in the
    /// HUD's order (the HUD alpha 0x781148 is 1 here).
    /// </summary>
    private static int ListAlpha(GameHost host)
    {
        float a = MathF.Max(0f, host.TextFade - 0.5f);
        a += a;
        a *= host.Wait.WindowAlpha;
        return (int)(a * 256f);
    }

    /// <summary>A vertex alpha byte after the list executor (VA 0xDA9BF..0xDAA11): above 255 the list is drawn as it is, else every byte becomes (b x l) >> 8.</summary>
    private static uint Faded(int alpha, int listAlpha) => (uint)(listAlpha > 255 ? alpha : (alpha * listAlpha) >> 8);

    private static DrawCmd[] Draw(GameHost host, DisplayList list)
    {
        list.Reset(host.Frame);
        host.Step(default, list);
        return list.Commands.ToArray();
    }

    private static DrawCmd[] PageGlyphs(GameHost host, DisplayList list) => Draw(host, list).Where(c => c.Texture.Kind == TextureKind.GlyphPage).ToArray();

    /// <summary>The picture of window 0 (DISP_PARTS child 11, textbox.md 7) among the commands of a frame.</summary>
    private static DrawCmd[] WindowPictures(DrawCmd[] frame) =>
        frame.Where(c => c.Texture is { Kind: TextureKind.UiTile } t && t.A == (int)UiSet.DispParts && t.C == 11).ToArray();

    [Fact]
    public void APageFadesOutAndInWithTheListAlphaOfTheOriginal()
    {
        const string lines = "_ZM00101($000001@e);_WKAD(F823,1);_ZM00201($000002@e);_WKAD(F823,1);_ZM00301($000003@e);";
        GameHost host = Start(Page + lines + "_WTTM(1000,1);_CLO4(600);_WTTM(800,1);_CLO5(600);_WTTM(800,1);_END_();", out GameRig rig);
        host.Config.Text28 = 1;
        host.Config.TextDraw26 = 1;
        rig.Run(h => h.PageMessages.Count == 3 && h.Wait.Timer > 0, 600);
        var list = new DisplayList(1024);
        bool closing = false, hidden = false, opening = false, halfway = false;
        for (int frame = 0; frame < 200; frame++)
        {
            DrawCmd[] glyphs = PageGlyphs(host, list);
            int l = ListAlpha(host);
            if (l == 0)
            {
                // from T = 0.5 down the whole page text is gone: fill, outline and shadow reach zero together
                Assert.Empty(glyphs);
            }
            else
            {
                // the last glyph: shadow 0.66, the outline with its own 2 max(0, T - 0.5) from the block draw, the fill; each then scaled by the list alpha
                int outline = (int)Math.Round(255.0 * 2.0 * Math.Max(0.0, host.TextFade - 0.5));
                Assert.Equal(Faded(168, l), glyphs[^3].V0.Rgba >> 24);
                Assert.Equal(Faded(outline, l) << 24, glyphs[^2].V0.Rgba);
                Assert.Equal(Faded(255, l), glyphs[^1].V0.Rgba >> 24);
                Assert.True(glyphs[2].V0.Rgba >> 24 < glyphs[^1].V0.Rgba >> 24 || l < 8, "the earlier line stays dimmed");
                halfway |= l is > 64 and < 192;
            }

            closing |= host.TextFade is > 0.5f and < 1f && !hidden;
            hidden |= host.TextFade == 0f;
            opening |= host.TextFade is > 0.5f and < 1f && hidden;
            if (opening && host.TextFade == 1f)
            {
                break;
            }
        }

        Assert.True(closing && hidden && opening && halfway);
        Assert.Equal(1f, host.TextFade);
        DrawCmd[] shown = PageGlyphs(host, list);
        Assert.Equal(168u, shown[^3].V0.Rgba >> 24);
        Assert.Equal(0xFF000000u, shown[^2].V0.Rgba);
        Assert.Equal(255u, shown[^1].V0.Rgba >> 24);
    }

    [Theory]
    [InlineData(0.5f)]
    [InlineData(0.25f)]
    [InlineData(0.9f)]
    public void AWindowFadeScalesFillOutlineAndShadowAlike(float windowFade)
    {
        GameHost host = Start(Page + "_ZM00101($000002@e);_WTTM(2000,1);_END_();", out GameRig rig);
        host.Config.Text28 = 1;
        host.Config.TextDraw26 = 1;
        rig.Run(h => h.PageMessages.Count == 1 && h.Wait.Timer > 0, 600);
        host.SetNamePlate("A"u8);
        var list = new DisplayList();
        host.Wait.WindowAlpha = windowFade;
        DrawCmd[] glyphs = PageGlyphs(host, list);
        int l = ListAlpha(host);
        Assert.Equal(1f, host.TextFade);
        Assert.InRange(l, 1, 255);
        Assert.Equal(5 * 3, glyphs.Length);
        // name plate and message alike; the block draw's own alpha carries no window fade (VA 0x55CB0..0x560DD), so the outline is not squared
        for (int g = 0; g < glyphs.Length; g += 3)
        {
            Assert.Equal(Faded(168, l), glyphs[g].V0.Rgba >> 24);
            Assert.Equal(Faded(255, l) << 24, glyphs[g + 1].V0.Rgba);
            Assert.Equal(Faded(255, l), glyphs[g + 2].V0.Rgba >> 24);
        }
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    [InlineData(1, 1)]
    public void InstantFadesIncludeTheNamePlateAndRespectTheTextOptions(int outline, int shadow)
    {
        GameHost host = Start(Page + "_ZM00101($000002@e);_CLO4(0);_WTTM(300,1);_CLO5(0);_WTTM(300,1);_END_();", out GameRig rig);
        host.Config.Text28 = (ushort)shadow;
        host.Config.TextDraw26 = (ushort)outline;
        rig.Run(h => h.TextFade == 0f && h.Wait.Timer > 0, 600);
        host.SetNamePlate("A"u8);
        var list = new DisplayList();
        Assert.Empty(PageGlyphs(host, list));
        rig.Run(h => h.TextFade == 1f, 60);
        DrawCmd[] glyphs = PageGlyphs(host, list);
        Assert.Equal(5 * (1 + outline + shadow), glyphs.Length);
        Assert.All(glyphs, c => Assert.True(c.V0.Rgba >> 24 is 255 or 168, "every glyph has its own alpha once the text is back"));
    }

    [Fact]
    public void AnEarlierMessageKeepsItsDimUnderAWindowFadeAndTheFadeEntersOnce()
    {
        // the block draw of an earlier message gets its dim and nothing else (VA 0x559D5: xmm2 = [rbp - 0x7C]); v0.1.13 multiplied the window fade in as well
        GameHost host = Start(Page + "_ZM00101($000002@e);_WKAD(F823,1);_ZM00201($000003@e);_WTTM(5000,1);_END_();", out GameRig rig);
        host.Config.Text28 = 1;
        host.Config.TextDraw26 = 1;
        rig.Run(h => h.PageMessages.Count == 2 && h.DimAlpha(0) <= 100.0 / 255.0, 600);
        Assert.Equal(100.0 / 255.0, host.DimAlpha(0), 9);
        var list = new DisplayList();
        host.Wait.WindowAlpha = 0.5f;
        DrawCmd[] glyphs = PageGlyphs(host, list);
        int l = ListAlpha(host);
        Assert.InRange(l, 1, 255);
        Assert.Equal(Faded(66, l), glyphs[0].V0.Rgba >> 24); // shadow: 0.66 x 100
        Assert.Equal(Faded(39, l) << 24, glyphs[1].V0.Rgba); // outline: 100 x 100 / 255, black
        Assert.Equal(Faded(100, l), glyphs[2].V0.Rgba >> 24); // fill
    }

    [Fact]
    public void OutsideStoryPagesTheTextFadeIsNotPartOfTheListAlpha()
    {
        // F822 != 1 (VA 0x55565): the word is the window fade alone, so at T = 0 the fill is still there; only the outline has T in it, from the block draw
        GameHost host = Start("_WKAD(F823,1);_WNTY(0);_ZM00101($000002@e);_WTTM(1000,1);_CLO4(0);_WTTM(3000,1);_END_();", out GameRig rig);
        host.Config.Text28 = 0;
        host.Config.TextDraw26 = 1;
        rig.Run(h => h.PageMessages.Count == 1 && h.TextFade == 0f, 600);
        Assert.Equal(0f, host.TextFade);
        Assert.NotEqual(1, host.F(822));
        var list = new DisplayList();
        host.Wait.WindowAlpha = 0.5f;
        DrawCmd[] glyphs = PageGlyphs(host, list);
        int l = (int)(host.Wait.WindowAlpha * 256f);
        Assert.InRange(l, 1, 255);
        Assert.Equal(4 * 2, glyphs.Length);
        DrawCmd[] fills = glyphs.Where(c => (c.V0.Rgba & 0x00FFFFFFu) != 0).ToArray();
        Assert.Equal(4, fills.Length);
        Assert.All(fills, c => Assert.Equal(Faded(255, l), c.V0.Rgba >> 24));
        Assert.All(glyphs.Where(c => (c.V0.Rgba & 0x00FFFFFFu) == 0), c => Assert.Equal(0u, c.V0.Rgba >> 24));
    }

    [Fact]
    public void TheWindowPictureFadesWithThePageTextOnATextFade()
    {
        // the HUD draws the window list 0x1D nested with the same alpha word as the text list 0x1E (VA 0x551F9..0x55809)
        GameHost host = Start(Page + "_ZM00101($000002@e);_WTTM(1000,1);_CLO4(600);_WTTM(800,1);_CLO5(600);_WTTM(800,1);_END_();", out GameRig rig);
        rig.Run(h => h.PageMessages.Count == 1 && h.Wait.Timer > 0, 600);
        var list = new DisplayList(1024);
        bool faded = false, gone = false, back = false;
        for (int frame = 0; frame < 200 && !back; frame++)
        {
            DrawCmd[] window = WindowPictures(Draw(host, list));
            int l = ListAlpha(host);
            if (l == 0)
            {
                Assert.Empty(window);
                gone = true;
            }
            else
            {
                DrawCmd picture = Assert.Single(window);
                int own = (int)Math.Round(host.Wait.WindowAlpha * 255.0);
                Assert.Equal(Faded(own, l), picture.V0.Rgba >> 24);
                faded |= l is > 64 and < 192;
                back = gone && l > 255;
            }
        }

        Assert.True(faded && gone && back);
    }

    [Theory]
    [InlineData(0.5f)]
    [InlineData(0.25f)]
    [InlineData(0.9f)]
    public void OnAWindowFadeTheFadeEntersTheWindowPictureTwice(float windowFade)
    {
        // once in the picture's own colour (VA 0x541FD) and once in the alpha word of its list
        GameHost host = Start(Page + "_ZM00101($000002@e);_WTTM(2000,1);_END_();", out GameRig rig);
        rig.Run(h => h.PageMessages.Count == 1 && h.Wait.Timer > 0, 600);
        var list = new DisplayList();
        host.Wait.WindowAlpha = windowFade;
        DrawCmd picture = Assert.Single(WindowPictures(Draw(host, list)));
        int l = ListAlpha(host);
        Assert.InRange(l, 1, 255);
        int own = (int)Math.Round(host.Wait.WindowAlpha * 255.0);
        Assert.Equal(Faded(own, l), picture.V0.Rgba >> 24);
    }

    [Fact]
    public void WhileTheTextIsHiddenTheWindowPictureIsNotDrawnEither()
    {
        // F1103 != 0 skips the record that draws the window list (VA 0x550F7 / 0x551D9), although the window fade is still running
        GameHost host = Start(Page + "_ZM00101($000001@e);_WTTM(3000,1);_CLO3();_WTTM(3000,1);_END_();", out GameRig rig);
        rig.Run(h => (h.Wait.Bits & WaitBits.Shown) != 0, 400);
        var list = new DisplayList(2048);
        Assert.Single(WindowPictures(Draw(host, list)));
        rig.Run(h => h.F(1103) == 1, 400);
        Assert.Equal(1, host.F(1103));
        DrawCmd[] frame = Draw(host, list);
        Assert.True(host.Wait.WindowAlpha > 0f, "the window fade is still running");
        Assert.Empty(WindowPictures(frame));
    }

    [Fact]
    public void ALayerChangeThatHidesTheTextTakesTheWindowPictureWithItWhileTheWindowStaysOpen()
    {
        // _FADS with its hide argument sets F1103 and leaves the window target and the window fade alone (VA 0x8164A): the record of the window list is skipped
        // all the same (VA 0x550F7), and the picture is back with the next message
        GameHost host = Start(Page + "_ZM00101($000001@e);_WTTM(500,1);_FADS(1,0,0,1);_WTTM(3000,1);_ZM00201($000002@e);_WTTM(3000,1);_END_();", out GameRig rig);
        rig.Run(h => (h.Wait.Bits & WaitBits.Shown) != 0, 400);
        var list = new DisplayList(2048);
        Assert.Single(WindowPictures(Draw(host, list)));
        rig.Run(h => h.F(1103) == 1, 400);
        Assert.Equal(1, host.F(1103));
        Assert.Equal(1, host.Wait.WindowTarget);
        Assert.Equal(1f, host.Wait.WindowAlpha);
        Assert.Empty(WindowPictures(Draw(host, list)));
        rig.Run(h => h.F(1103) == 0 && h.TextFade == 1f, 600);
        Assert.Single(WindowPictures(Draw(host, list)));
    }

    [Fact]
    public void AtAChoiceThePageTextIsDrawnAfterTheChoiceScreen()
    {
        // the HUD emits the record of the window list 0x1D (VA 0x55809), then the choice screen draws into the parent list (VA 0x5511D), and only then the record of
        // the page text list 0x1E (VA 0x555C1): the vignette of the choice screen darkens the scene and the window, and the question lies on top of it
        GameHost host = Start(Page + "_ZM00101($000001@e);_SELR(0,$000002);_SELR(1,$000003);_SELD(_D000,5);_GOTS(_D000,A,B);_ZZ00101(A);_END_();_ZZ00201(B);_END_();", out GameRig rig);
        rig.Run(h => h.ChoiceSelectable, 600);
        Assert.True(host.ChoiceSelectable);
        var list = new DisplayList(2048);
        DrawCmd[] frame = Draw(host, list);
        int window = Array.FindIndex(frame, c => c.Texture is { Kind: TextureKind.UiTile } t && t.A == (int)UiSet.DispParts && t.C == 11);
        int vignette = Array.FindIndex(frame, c => c.Texture is { Kind: TextureKind.UiTile } t && t.A == (int)UiSet.SelectParts && t.C == 5);
        int lastOfChoice = Array.FindLastIndex(frame, c => c.Texture is { Kind: TextureKind.UiTile } t && t.A == (int)UiSet.SelectParts);
        Assert.True(window >= 0 && vignette > window, "the window picture is under the vignette");

        // the question is the first line of the page; the two choice lines are further down the screen
        float top = frame.Where(c => c.Texture.Kind == TextureKind.GlyphPage).Min(c => c.V0.Y);
        int[] question = Enumerable.Range(0, frame.Length).Where(i => frame[i].Texture.Kind == TextureKind.GlyphPage && frame[i].V0.Y < top + 60f).ToArray();
        int[] lines = Enumerable.Range(0, frame.Length).Where(i => frame[i].Texture.Kind == TextureKind.GlyphPage && frame[i].V0.Y >= top + 60f).ToArray();
        Assert.True(question.Length >= 20, "the question is drawn");
        Assert.True(lines.Length >= 10, "the choice lines are drawn");
        Assert.True(question.Min() > vignette, "the question is drawn over the vignette");
        Assert.True(question.Min() > lines.Max() && question.Min() > lastOfChoice, "the page text list follows the whole choice screen");
    }

    private const string QuestionAndTwoLines = Page + "_ZM00101($000001@e);_SELR(0,$000002);_SELR(1,$000003);_SELD(_D000,5);_GOTS(_D000,A,B);_ZZ00101(A);_END_();_ZZ00201(B);_END_();";

    // the glyph quads of the choice lines: the question is the first line of the page, the lines are further down the screen
    private static DrawCmd[] ChoiceLineGlyphs(DrawCmd[] frame)
    {
        float top = frame.Where(c => c.Texture.Kind == TextureKind.GlyphPage).Min(c => c.V0.Y);
        return frame.Where(c => c.Texture.Kind == TextureKind.GlyphPage && c.V0.Y >= top + 60f).ToArray();
    }

    [Fact]
    public void TheChoiceLinesAreRevealedWhileTheChoiceScreenFadesIn()
    {
        // the line loop of the choice screen advances every head at each call, whatever the phase (VA 0xA70BC..0xA70EA); phase 0 only raises the alpha
        // (VA 0xA625F..0xA62C0, 25 frames)
        GameHost host = Start(QuestionAndTwoLines, out GameRig rig);
        rig.Run(h => h.ChoiceOpen, 600);
        var list = new DisplayList(2048);
        host.Step(default);
        host.Step(default);
        int early = ChoiceLineGlyphs(Draw(host, list)).Length;
        for (int i = 0; i < 14; i++)
        {
            host.Step(default);
        }

        DrawCmd[] lines = ChoiceLineGlyphs(Draw(host, list));
        int later = lines.Length;
        Assert.Equal(0, host.ChoicePhase);
        Assert.True(later > early && later >= 8, $"{early} then {later} glyph quads of the choice lines during the fade-in");

        // the text of a line does not carry the alpha of the choice screen (VA 0xA7111): it is opaque while the vignette is still fading in
        Assert.InRange(host.ChoiceAlpha, 0.5f, 0.9f);
        Assert.Equal(255u, lines.Max(c => c.V0.Rgba >> 24));
    }

    // the long line as a choice: its reveal takes longer than the 25 frames of the fade-in. It is the first line of one list and the last of the other
    private const string LongLineChoice = Page + "_ZM00101($000002@e);_SELR(0,$000001);_SELR(1,$000003);_SELD(_D000,5);_GOTS(_D000,A,B);_ZZ00101(A);_END_();_ZZ00201(B);_END_();";

    private const string LongLineLastChoice = Page + "_ZM00101($000002@e);_SELR(0,$000003);_SELR(1,$000001);_SELD(_D000,5);_GOTS(_D000,A,B);_ZZ00101(A);_END_();_ZZ00201(B);_END_();";

    private static InputFrame Press(PadButtons b) => new() { Held = b, Pressed = b, Repeated = b };

    private static void Step(GameHost host, DisplayList list, in InputFrame input)
    {
        list.Reset(host.Frame);
        host.Step(input, list);
    }

    [Fact]
    public void AChoiceLineCountsAsDrawnOnceTheHeadHasReachedItsLastGlyph()
    {
        // the block draw skips a record only when its counter is above the head (VA 0xC95A0..0xC95A4), and with head == tail it draws every other record
        // opaque (VA 0xC95BC..0xC95D0): it returns 1 from head == counter on (VA 0xC9E04)
        Assert.False(GameHost.LineDrawn(MathF.BitDecrement(22f), 22));
        Assert.True(GameHost.LineDrawn(22f, 22));
        Assert.True(GameHost.LineDrawn(MathF.BitIncrement(22f), 22));
        Assert.True(GameHost.LineDrawn(WaitState.Instant, 22));
    }

    private static int Shown(DrawCmd[] glyphs) => glyphs.Count(c => (c.V0.Rgba >> 24) != 0);

    [Theory]
    [InlineData(LongLineChoice)]
    [InlineData(LongLineLastChoice)]
    public void AChoiceCanBeSelectedOneFrameAfterItsLastGlyphIsDrawnAndAnsweredFromTheNext(string script)
    {
        // the block draw of a line returns 1 once its last glyph is opaque, which with head == tail is head >= counter (VA 0xC9598..0xC95D0, 0xC9E04). The
        // flag is stored per line (VA 0xA7138), and phase 1 ends in the next update that finds every flag set (VA 0xA62FD..0xA6328). The port waited until
        // the head was 3 counters past the last glyph, the rule of the page text, whose tail runs 3 behind its head
        GameHost host = Start(script, out GameRig rig);
        rig.Run(h => h.ChoiceOpen, 600);
        var list = new DisplayList(2048);
        var counts = new List<int>();
        var phases = new List<int>();
        for (int i = 0; i < 200 && !host.ChoiceSelectable; i++)
        {
            counts.Add(Shown(ChoiceLineGlyphs(Draw(host, list))));
            phases.Add(host.ChoicePhase);
        }

        Assert.True(host.ChoiceSelectable);
        int full = Shown(ChoiceLineGlyphs(Draw(host, list)));
        int first = counts.IndexOf(full);                             // the first frame that drew every glyph of both lines
        Assert.True(first > 25, $"the reveal of the long line ended in frame {first}, inside the fade-in");
        Assert.Equal(1, phases[first]);                               // the reveal went on after the fade-in
        Assert.True(counts[first - 1] < full);
        Assert.Equal(first + 1, counts.Count - 1);                    // and the next update found it drawn

        // that update sets phase 2 and returns without reading a key (VA 0xA65AF..0xA65DE): Down in it does nothing, Down in the next one goes to the
        // first line, and Decide in the one after answers
        host = Start(script, out rig);
        rig.Run(h => h.ChoiceOpen, 600);
        for (int i = 0; i <= first; i++)
        {
            Draw(host, list);
        }

        Assert.Equal(1, host.ChoicePhase);
        Step(host, list, Press(PadButtons.Down));
        Assert.True(host.ChoiceSelectable);
        Assert.Equal(-1, host.ChoiceCursor);
        Step(host, list, Press(PadButtons.Down));
        Assert.Equal(0, host.ChoiceCursor);
        Step(host, list, Press(PadButtons.Decide));
        Assert.Equal(3, host.ChoicePhase);
    }

    [Fact]
    public void TheChosenLineStaysUntilTheChoiceEnds()
    {
        // phase 3 draws the chosen line with the constant alpha 1.0 (VA 0xA7111) until the flash has run out on frame 51. The alpha of the choice screen, which
        // fades the vignette and the effects, is 0 from frame 36 on (system_flow.md 5.2, 5.3)
        GameHost host = Start(QuestionAndTwoLines, out GameRig rig);
        rig.Run(h => h.ChoiceSelectable, 600);
        var list = new DisplayList(2048);
        float chosenRow = ChoiceLineGlyphs(Draw(host, list)).Max(c => c.V0.Y);    // line 1 is the lower of the two
        Assert.True(host.HoverChoice(1));
        host.Step(new InputFrame { Pressed = PadButtons.Decide });
        Assert.Equal(3, host.ChoicePhase);
        int frames = 0;
        int alone = 0;
        while (frames < 100)
        {
            DrawCmd[] frame = Draw(host, list);
            if (!host.ChoiceOpen)
            {
                break;
            }

            frames++;
            DrawCmd[] line = ChoiceLineGlyphs(frame);
            Assert.True(line.Length >= 10, $"frame {frames}: {line.Length} glyph quads of the chosen line");
            Assert.True(line.Max(c => c.V0.Y) - line.Min(c => c.V0.Y) < 40f, $"frame {frames}: only the chosen line is drawn");
            Assert.True(Math.Abs(line.Max(c => c.V0.Y) - chosenRow) < 4f, $"frame {frames}: the line drawn is the chosen one");
            Assert.Equal(255u, line.Max(c => c.V0.Rgba >> 24));
            if (host.ChoiceAlpha == 0f)
            {
                alone++;
                Assert.DoesNotContain(frame, c => c.Texture is { Kind: TextureKind.UiTile } t && t.A == (int)UiSet.SelectParts);
            }
        }

        Assert.Equal(50, frames);                                      // the flash runs out on frame 51 (-0.02 a frame)
        Assert.Equal(15, alone);                                       // the alpha of the choice screen is 0 from frame 36 on (-0.028 a frame)
    }

    [Fact]
    public void AfterTheDecisionThePageTextStillLiesOverTheEffectsOfTheChoiceScreen()
    {
        // the ring, the blue bands and the lens flare of the decided line belong to the choice screen (VA 0xA7682..0xA782D) and so lie under the page text list
        GameHost host = Start(QuestionAndTwoLines, out GameRig rig);
        rig.Run(h => h.ChoiceSelectable, 600);
        Assert.True(host.HoverChoice(0));
        host.Step(new InputFrame { Pressed = PadButtons.Decide });
        for (int i = 0; i < 5; i++)
        {
            host.Step(default);
        }

        var list = new DisplayList(2048);
        DrawCmd[] frame = Draw(host, list);
        Assert.Equal(3, host.ChoicePhase);
        int ring = Array.FindIndex(frame, c => c.Texture is { Kind: TextureKind.UiTile } t && t.A == (int)UiSet.SelectParts && t.C == 3);
        int lastOfChoice = Array.FindLastIndex(frame, c => c.Texture is { Kind: TextureKind.UiTile } t && t.A == (int)UiSet.SelectParts);
        float top = frame.Where(c => c.Texture.Kind == TextureKind.GlyphPage).Min(c => c.V0.Y);
        int question = Array.FindIndex(frame, c => c.Texture.Kind == TextureKind.GlyphPage && c.V0.Y < top + 60f);
        Assert.True(ring >= 0, "the ring of the decided line is drawn");
        Assert.True(question > lastOfChoice, "the page text follows the effects of the decided line");
    }

    [Fact]
    public void ARevealedMessageIsDrawnAndAClo3HidesItAtOnceWhileTheWindowIsStillFading()
    {
        GameHost host = Start(Page + "_ZM00101($000001@e);_WTTM(3000,1);_CLO3();_WTTM(3000,1);_END_();", out GameRig rig);
        rig.Run(h => (h.Wait.Bits & WaitBits.Shown) != 0, 400);
        Assert.Equal(0, host.F(1103));
        Assert.True(Glyphs(host) >= 20, "the revealed message is drawn");
        int guard = 0;
        while (host.F(1103) == 0 && guard++ < 400)
        {
            host.Step(default);
        }

        Assert.Equal(1, host.F(1103));
        Assert.True(host.Wait.WindowAlpha > 0f, "the window is still fading out");
        Assert.Equal(0, Glyphs(host));
    }

    [Fact]
    public void ALayerChangeThatHidesTheTextHidesThePageUntilTheNextMessage()
    {
        GameHost host = Start(Page + "_ZM00101($000001@e);_WTTM(500,1);_FADS(1,0,0,1);_WTTM(3000,1);_ZM00201($000002@e);_WTTM(3000,1);_END_();", out GameRig rig);
        rig.Run(h => (h.Wait.Bits & WaitBits.Shown) != 0, 400);
        Assert.True(Glyphs(host) >= 20);
        rig.Run(h => h.F(1103) == 1, 400);
        Assert.Equal(1, host.F(1103));
        Assert.Equal(0, Glyphs(host));
        rig.Run(h => h.F(1103) == 0, 600);
        Assert.Equal(0, host.F(1103));
        rig.Run(h => (h.Wait.Bits & WaitBits.Shown) != 0, 400);
        Assert.True(Glyphs(host) >= 4, "the next message is drawn");
    }

    [Fact]
    public void AListChoiceDoesNotSetF1103AndTheQuestionStaysOnThePage()
    {
        GameHost host = Start(Page + "_ZM00101($000001@e);_SELR(0,$000002);_SELR(1,$000003);_SELD(_D000,5);_GOTS(_D000,A,B);_ZZ00101(A);_END_();_ZZ00201(B);_END_();", out GameRig rig);
        rig.Run(h => h.ChoiceOpen, 400);
        Assert.Equal(ChoiceKind.List, host.ChoiceKind);
        Assert.Equal(0, host.F(1103));
        int guard = 0;
        while (!host.ChoiceSelectable && guard++ < 200)
        {
            host.Step(default);
        }

        Assert.True(host.ChoiceSelectable);
        // the 20 letters of the question (fill and outline quads) plus the two lines
        Assert.True(Glyphs(host) >= 20 + 10, "the question and the lines are drawn");
    }

    [Fact]
    public void ASpeechBubbleWindowDrawsItsTextAtTheBubblesOwnOriginNotAtTheFullScreenOne()
    {
        // package K15: the QA scenes set F1105 to a bubble index; the page text used to start at the full-screen origin for every window
        string full = Page + "_ZM00101($000001@e);_WTTM(3000,1);_END_();";
        string bubble = "_WKST(F1105,eq,5);" + Page + "_ZM00101($000001@e);_WTTM(3000,1);_END_();";
        double FirstX(string script)
        {
            GameHost host = Start(script, out GameRig rig);
            rig.Run(h => (h.Wait.Bits & WaitBits.Shown) != 0, 400);
            var list = new DisplayList(2048);
            list.Reset(host.Frame);
            host.Step(default, list);
            foreach (DrawCmd c in list.Commands)
            {
                if (c.Texture.Kind == TextureKind.GlyphPage)
                {
                    return c.V0.X;
                }
            }

            return double.NaN;
        }

        double fullX = FirstX(full);
        double bubbleX = FirstX(bubble);
        Assert.InRange(fullX, 80.0, 140.0);                     // (30, 35) units * 3 px
        Assert.InRange(bubbleX, 600.0, 700.0);                  // bubble 5: text origin (213.5, 244.5) units = 640 px
    }
}
