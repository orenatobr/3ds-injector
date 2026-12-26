using Avalonia.Headless;
using Avalonia.Threading;
using Injector.Core;
using Injector.Core.Formats;

namespace Injector.App;

/// <summary>Drives the real window through both modes (<c>INJECTOR_UITEST=1</c>) and checks what it shows and writes.</summary>
internal static class UiSelfTest
{
    public static async Task<int> RunAsync(MainWindow w)
    {
        var failures = 0;
        void Check(string name, bool ok)
        {
            Console.WriteLine(ok ? $"PASS {name}" : $"FAIL {name}");
            if (!ok) failures++;
        }
        var dir = Environment.GetEnvironmentVariable("INJECTOR_TESTDIR") is { Length: > 0 } fixedDir
            ? Directory.CreateDirectory(fixedDir).FullName
            : Directory.CreateTempSubdirectory("injector-uitest-").FullName;
        try
        {
            var tpl = Path.Combine(dir, "GBA", "t.cia");
            Directory.CreateDirectory(Path.GetDirectoryName(tpl)!);
            File.WriteAllBytes(tpl, Synthetic.GbaTemplate());
            var gba = Path.Combine(dir, "My Game (Europe).gba");
            File.WriteAllBytes(gba, Synthetic.GbaRom(1 << 20, "MYGAME", "ABCD", "FLASH1M_V103"));
            var n64 = Path.Combine(dir, "Hero 64 (USA).z64");
            File.WriteAllBytes(n64, Synthetic.N64Rom(0x30000));

            w.Pick(GameSystem.Gba);
            await Pump();
            // a picture alone (no template yet) already shows in the preview
            w.UsePicture(DemoPicture());
            await Task.Delay(500); await Pump();
            Check("picture shows in the preview before a template is chosen", w.IconShown);
            w.ClearPicture();
            await Pump();
            Check("starts unable to build", !w.CanBuild && w.Hint.Contains("choose a ROM"));
            Check("no template at the start", !w.TemplateChosen);
            await w.LoadRomAsync(gba);
            w.SetOutput(Path.Combine(dir, "own", "no-template.cia"));
            await Task.Delay(500); await Pump();
            Check("GBA is ready without a template", w.CanBuild);
            var ownBase = await w.BuildAsync();
            Check("GBA CIA written on the app's own base", ownBase is not null && Ncch.Parse(Cia.Parse(File.ReadAllBytes(ownBase.Path)).Content).ProductCode == "AGB-P-ABCD");
            await w.FindTemplateAsync([dir]);
            Check("the template is found by itself in a GBA folder", w.TemplateChosen);
            await w.LoadRomAsync(gba);
            Check("GBA ROM recognised", w.RomStatusText.Contains("MYGAME"));
            Check("title defaults from the file name", w.TitleValue == "My Game");
            Check("GBA waits for the output path", !w.CanBuild || w.Hint.Length == 0);
            w.SetOutput(Path.Combine(dir, "out", "My Game.cia"));
            await Task.Delay(600); await Pump();
            Check("GBA ready to build" + (w.CanBuild ? "" : " (" + w.Hint + ")"), w.CanBuild);
            Check("preview drawn", w.IconShown);
            if (Environment.GetEnvironmentVariable("INJECTOR_SCREENSHOTS") is { Length: > 0 }) { w.UsePicture(DemoPicture()); w.Height = 1180; await Task.Delay(600); await Pump(); }
            Shot(w, "gba-ready");
            var gbaResult = await w.BuildAsync();
            Shot(w, "gba-done");
            Check("GBA CIA written", gbaResult is not null && File.Exists(gbaResult.Path) && Cia.Parse(File.ReadAllBytes(gbaResult.Path)).TitleId != 0);

            w.ClearTemplate();   // an N64 title needs no template: the app draws its own look
            w.Pick(GameSystem.N64);
            await Pump();
            Check("mode switch clears the form", !w.CanBuild);
            await w.LoadRomAsync(n64);
            Check("N64 ROM recognised", w.RomStatusText.Contains("TEST GAME"));
            Check("N64 title defaults from the file name", w.TitleValue == "Hero 64");
            w.SetTitle("Hero 64");
            w.SetOutput(Path.Combine(dir, "hero.cia"));
            await Task.Delay(600); await Pump();
            Check("N64 ready to build", w.CanBuild);
            Shot(w, "n64-ready");
            var n64Result = await w.BuildAsync();
            Check("N64 CIA written without a template", n64Result is not null && Ncch.Parse(Cia.Parse(File.ReadAllBytes(n64Result.Path)).Content).ExeFs.Get("banner").Length > 0);

            // the labels folder: a picture named like the ROM is taken by itself
            var labels = Path.Combine(dir, "labels");
            Directory.CreateDirectory(labels);
            File.WriteAllBytes(Path.Combine(labels, "Hero 64 (Europe).png"), DemoPicture());
            await w.UseLabelFolderAsync(labels);
            Check("the picture of the labels folder is used for the ROM", w.PictureFromFolder);
            w.ClearPicture();
            await Pump();
            Check("a picture removed by hand is not brought back", !w.PictureFromFolder);
            await w.UseLabelFolderAsync(labels);
            Check("choosing the folder again finds it", w.PictureFromFolder);

            // the experimental 3D cartridge banner
            w.SetCartridge(true);
            w.SetOutput(Path.Combine(dir, "cart.cia"));
            if (Environment.GetEnvironmentVariable("INJECTOR_SCREENSHOTS") is { Length: > 0 }) w.Height = 1180;
            await Task.Delay(700); await Pump();
            Check("cartridge preview drawn", w.IconShown && w.CanBuild);
            Shot(w, "n64-cartridge");
            var cartResult = await w.BuildAsync();
            Check("N64 CIA written with the cartridge banner", cartResult is not null
                && new Injector.Core.Art.Cgfx(Injector.Core.Art.Banner.Parse(Ncch.Parse(Cia.Parse(File.ReadAllBytes(cartResult.Path)).Content).ExeFs.Get("banner")).Cgfx).Models()[0].Animations.Count == 1);
            w.SetCartridge(false);

            w.SetOutput(n64);
            await Pump();
            var refused = await w.BuildAsync();
            Check("refuses to overwrite the ROM", refused is null);
        }
        catch (Exception e)
        {
            Console.WriteLine($"FAIL exception: {e}");
            failures++;
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
        Console.WriteLine(failures == 0 ? "ALL PASS" : $"{failures} FAILED");
        return failures == 0 ? 0 : 1;
    }

    /// <summary>With INJECTOR_SCREENSHOTS=folder, saves what the window looks like at this point (used for the README and for review).</summary>
    private static void Shot(MainWindow w, string name)
    {
        if (Environment.GetEnvironmentVariable("INJECTOR_SCREENSHOTS") is not { Length: > 0 } dir) return;
        Directory.CreateDirectory(dir);
        w.CaptureRenderedFrame()?.Save(Path.Combine(dir, name + ".png"));
    }

    /// <summary>A made-up title screen for the pictures of the window.</summary>
    private static byte[] DemoPicture()
    {
        using var bmp = new SkiaSharp.SKBitmap(320, 240);
        using (var c = new SkiaSharp.SKCanvas(bmp))
        {
            using var shader = SkiaSharp.SKShader.CreateLinearGradient(new(0, 0), new(320, 240), [new SkiaSharp.SKColor(30, 60, 140), new SkiaSharp.SKColor(230, 120, 40)], SkiaSharp.SKShaderTileMode.Clamp);
            using var back = new SkiaSharp.SKPaint { Shader = shader };
            c.DrawRect(0, 0, 320, 240, back);
            using var ink = new SkiaSharp.SKPaint { Color = SkiaSharp.SKColors.White, IsAntialias = true };
            using var font = new SkiaSharp.SKFont(SkiaSharp.SKTypeface.Default, 44);
            c.DrawText("MY GAME", 160, 130, SkiaSharp.SKTextAlign.Center, font, ink);
        }
        return Injector.Core.Art.Images.Png(bmp);
    }

    private static Task Pump() => Dispatcher.UIThread.InvokeAsync(() => { }).GetTask();
}
