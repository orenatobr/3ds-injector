using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Ellipse = Avalonia.Controls.Shapes.Ellipse;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Injector.Core;
using Injector.Core.Formats;
using Injector.Core.Gba;
using Injector.Core.N64;

namespace Injector.App;

public sealed partial class MainWindow : Window
{
    /// <summary>The app version, from the assembly.</summary>
    public static string Version { get; } = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "dev";

    private static readonly HttpClient Http = new() { DefaultRequestHeaders = { { "User-Agent", "3ds-injector" } }, Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 8 << 20 };

    private readonly AppSettings _settings = AppSettings.Load();
    private string? _romPath, _lastResult;
    private GbaRomInfo? _gba;
    private N64RomInfo? _n64;
    private string _defaultSettings = N64Settings.Build(); // what the settings box shows until the user edits it
    private uint _suggestedId;
    private byte[]? _picture;
    private bool _titleEdited, _outEdited, _busy, _loading, _pictureFromFolder;
    private string _autoTitle = "", _autoOut = "";
    private CancellationTokenSource? _preview;
    private readonly BannerAnimator _animator;

    private GameSystem Mode => ModeN64.IsChecked == true ? GameSystem.N64 : GameSystem.Gba;

    public MainWindow()
    {
        InitializeComponent();
        _animator = new BannerAnimator(frame => BannerPreview.Source = frame, BannerPreview.InvalidateVisual);
        Opened += (_, _) => _animator.SetVisible(true);
        Closed += (_, _) => _animator.Dispose();
        PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) _animator.SetVisible(IsVisible); };
        VersionText.Text = $"Version {Version}. Game Boy Advance and Nintendo 64 games as installable 3DS titles.";
        SaveCombo.ItemsSource = new[] { "Automatic (detected from the ROM)" }.Concat(Enum.GetValues<GbaSave>().Select(SaveName)).ToList();
        SaveCombo.SelectedIndex = 0;
        SettingsBox.Text = _defaultSettings;

        ModeGba.IsCheckedChanged += (_, _) => { if (ModeGba.IsChecked == true) SwitchMode(); };
        ModeN64.IsCheckedChanged += (_, _) => { if (ModeN64.IsChecked == true) SwitchMode(); };
        AboutButton.Click += async (_, _) => await new AboutWindow().ShowDialog(this);
        RomBrowse.Click += async (_, _) => await BrowseRomAsync();
        OutBrowse.Click += async (_, _) => await BrowseOutputAsync();
        PictureBrowse.Click += async (_, _) => await BrowsePictureAsync();
        PictureDownload.Click += async (_, _) => await DownloadPictureAsync();
        PictureClear.Click += (_, _) => SetPicture(null, null);
        LabelsBrowse.Click += async (_, _) => await BrowseLabelsAsync();
        LabelsClear.Click += async (_, _) => await SetLabelFolderAsync(null);
        SettingsReset.Click += (_, _) => SettingsBox.Text = _defaultSettings;
        BuildButton.Click += async (_, _) => await BuildAsync();
        ShowButton.Click += (_, _) => RevealResult();
        TitleBox.TextChanged += (_, _) => { if (!_loading) _titleEdited = (TitleBox.Text ?? "") != _autoTitle; AfterEdit(suggestOutput: true); };
        YearBox.TextChanged += (_, _) => AfterEdit();
        IdAuto.IsCheckedChanged += (_, _) => { ApplyId(); AfterEdit(); };
        IdBox.TextChanged += (_, _) => AfterEdit();
        OutPath.TextChanged += (_, _) => { if (!_loading) _outEdited = (OutPath.Text ?? "") != _autoOut; AfterEdit(); };
        SaveCombo.SelectionChanged += (_, _) => AfterEdit();
        Cartridge.IsCheckedChanged += (_, _) => AfterEdit();

        _loading = true;
        if (_settings.Mode == "n64") ModeN64.IsChecked = true;
        _loading = false;
        SwitchMode();
        _ = SetLabelFolderAsync(_settings.LabelFolder is { } lf && Directory.Exists(lf) ? lf : null);
    }

    // ---- state helpers -------------------------------------------------------------------------------------------

    private static string SaveName(GbaSave s) => s switch
    {
        GbaSave.Eeprom8K => "EEPROM 8 KiB", GbaSave.Eeprom8KAlt => "EEPROM 8 KiB (alternative)",
        GbaSave.Eeprom64K => "EEPROM 64 KiB", GbaSave.Eeprom64KAlt => "EEPROM 64 KiB (alternative)",
        GbaSave.Flash512AtmelRtc => "Flash 512 Kbit, Atmel, with clock", GbaSave.Flash512Atmel => "Flash 512 Kbit, Atmel",
        GbaSave.Flash512SstRtc => "Flash 512 Kbit, SST, with clock", GbaSave.Flash512Sst => "Flash 512 Kbit, SST",
        GbaSave.Flash512PanasonicRtc => "Flash 512 Kbit, Panasonic, with clock", GbaSave.Flash512Panasonic => "Flash 512 Kbit, Panasonic",
        GbaSave.Flash1MMacronixRtc => "Flash 1 Mbit, Macronix, with clock", GbaSave.Flash1MMacronix => "Flash 1 Mbit, Macronix",
        GbaSave.Flash1MSanyoRtc => "Flash 1 Mbit, Sanyo, with clock", GbaSave.Flash1MSanyo => "Flash 1 Mbit, Sanyo",
        GbaSave.Sram => "SRAM / FRAM 32 KiB", _ => "No save memory",
    };

    private void SetStatus(Ellipse dot, TextBlock text, string state, string message)
    {
        dot.Classes.Set("good", state == "good"); dot.Classes.Set("bad", state == "bad"); dot.Classes.Set("warn", state == "warn");
        text.Classes.Set("good", state == "good"); text.Classes.Set("bad", state == "bad"); text.Classes.Set("warn", state == "warn");
        text.Text = message;
    }

    private static string CleanTitle(string stem)
    {
        var t = Regex.Replace(stem, @"\s*[\(\[][^\)\]]*[\)\]]", "").Trim();
        return t.Length > 0 ? t : stem;
    }

    private GbaSave? ChosenSave => SaveCombo.SelectedIndex > 0 ? (GbaSave)(SaveCombo.SelectedIndex - 1) : null;

    // ---- mode ----------------------------------------------------------------------------------------------------

    private void SwitchMode()
    {
        _loading = true;
        var gba = Mode == GameSystem.Gba;
        _settings.Mode = gba ? "gba" : "n64";
        _romPath = null; _gba = null; _n64 = null; _titleEdited = _outEdited = false;
        UseDefaultSettings(N64Settings.Build());
        RomPath.Text = ""; TitleBox.Text = ""; YearBox.Text = ""; OutPath.Text = ""; _autoTitle = _autoOut = ""; _picture = null; _lastResult = null;
        ResultText.Text = ""; NotesList.ItemsSource = null; LogBox.Text = ""; ShowButton.IsVisible = false;
        SetStatus(RomDot, RomStatus, "", gba ? "No ROM chosen" : "No ROM chosen");
        SetPicture(null, null);
        SavePanel.IsVisible = gba;
        N64Panel.IsVisible = !gba;
        RomBrowseText.Text = "Browse";
        SaveHint.Text = "";
        _loading = false;
        ApplyId();
        AfterEdit();
    }

    // ---- file pickers --------------------------------------------------------------------------------------------

    private async Task<string?> PickAsync(string title, string name, string[] patterns, string? folder)
    {
        var options = new FilePickerOpenOptions
        {
            Title = title, AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(name) { Patterns = patterns }, FilePickerFileTypes.All],
        };
        if (folder is not null && Directory.Exists(folder)) options.SuggestedStartLocation = await StorageProvider.TryGetFolderFromPathAsync(folder);
        var files = await StorageProvider.OpenFilePickerAsync(options);
        return files.Count == 0 ? null : files[0].TryGetLocalPath();
    }

    private async Task BrowseRomAsync()
    {
        var gba = Mode == GameSystem.Gba;
        var path = await PickAsync(gba ? "Choose a GBA ROM" : "Choose an N64 ROM", gba ? "GBA ROM" : "N64 ROM",
            gba ? ["*.gba", "*.agb", "*.bin"] : ["*.z64", "*.v64", "*.n64", "*.rom"], _settings.RomFolder);
        if (path is not null) await LoadRomAsync(path);
    }

    private async Task BrowsePictureAsync()
    {
        var path = await PickAsync("Choose a picture", "Pictures", ["*.png", "*.jpg", "*.jpeg", "*.bmp", "*.gif", "*.webp"], _settings.RomFolder);
        if (path is null) return;
        try { SetPicture(await File.ReadAllBytesAsync(path), Path.GetFileName(path)); }
        catch (IOException e) { SetStatus(PictureDot, PictureStatus, "bad", e.Message); }
    }

    private async Task BrowseOutputAsync()
    {
        var options = new FilePickerSaveOptions
        {
            Title = "Save the CIA as", DefaultExtension = "cia", ShowOverwritePrompt = true,
            SuggestedFileName = Path.GetFileName(OutPath.Text) is { Length: > 0 } n ? n : SafeFile(TitleBox.Text) + ".cia",
            FileTypeChoices = [new FilePickerFileType("CIA") { Patterns = ["*.cia"] }],
        };
        var folder = Path.GetDirectoryName(OutPath.Text ?? "") is { Length: > 0 } d ? d : _settings.OutputFolder;
        if (folder is not null && Directory.Exists(folder)) options.SuggestedStartLocation = await StorageProvider.TryGetFolderFromPathAsync(folder);
        var file = await StorageProvider.SaveFilePickerAsync(options);
        if (file?.TryGetLocalPath() is { } p) OutPath.Text = p;
    }

    private static string SafeFile(string? name) => N64Injector.SafeName(string.IsNullOrWhiteSpace(name) ? "game" : name!);

    // ---- loading inputs ------------------------------------------------------------------------------------------

    /// <summary>Reads a ROM, shows what was found and fills in the defaults (also used by the UI self-test).</summary>
    internal async Task LoadRomAsync(string path)
    {
        _romPath = path;
        _settings.RomFolder = Path.GetDirectoryName(path);
        RomPath.Text = path;
        try
        {
            var data = await File.ReadAllBytesAsync(path);
            var stem = Path.GetFileNameWithoutExtension(path);
            if (Mode == GameSystem.Gba)
            {
                _gba = GbaRomInfo.Read(data);
                _suggestedId = Injection.SuggestId(data, Injection.GbaIdFirst, Injection.GbaIdLast);
                SetStatus(RomDot, RomStatus, "good", $"{(_gba.Title.Length > 0 ? _gba.Title : "GBA ROM")}, game code {_gba.GameCode}, {data.Length / 1024.0 / 1024.0:0.#} MiB");
                SaveHint.Text = $"Detected: {SaveName(_gba.Save)}{(_gba.HasRtc ? " (the game has a clock)" : "")}." +
                    (_gba.SaveSizeIsGuess ? " EEPROM games do not say whether they have 8 or 64 KiB: if saving fails, choose 64 KiB." : "");
                SetDefaults(CleanTitle(stem) is { Length: > 0 } t ? t : _gba.Title);
            }
            else
            {
                var z64 = N64RomInfo.ToBigEndian(data);
                _n64 = N64RomInfo.Read(z64);
                UseDefaultSettings(N64Settings.For(_n64.Crc));
                _suggestedId = Injection.SuggestN64Id(z64);
                var known = N64Catalog.Known.TryGetValue(_n64.Crc, out var k) ? k : default;
                SetStatus(RomDot, RomStatus, "good", $"{(_n64.InternalName.Length > 0 ? _n64.InternalName : "N64 ROM")}, {data.Length / 1024.0 / 1024.0:0.#} MiB");
                SetDefaults(known.Title ?? CleanTitle(stem));
                if (known.Year > 0 && string.IsNullOrWhiteSpace(YearBox.Text)) YearBox.Text = known.Year.ToString(CultureInfo.InvariantCulture);
            }
        }
        catch (Exception e) when (e is InjectorException or IOException or UnauthorizedAccessException)
        {
            _gba = null; _n64 = null;
            UseDefaultSettings(N64Settings.Build());
            SetStatus(RomDot, RomStatus, "bad", e.Message);
        }
        ApplyId();
        await TryLabelFromFolderAsync();
        AfterEdit(suggestOutput: true);
    }

    /// <summary>Makes <paramref name="text"/> the default of the settings box; the box follows it unless the user edited it.</summary>
    private void UseDefaultSettings(string text)
    {
        if (SettingsBox.Text == _defaultSettings) SettingsBox.Text = text;
        _defaultSettings = text;
    }

    private void SetDefaults(string title)
    {
        _loading = true;
        if (!_titleEdited) { _autoTitle = title; TitleBox.Text = title; }
        _loading = false;
    }

    private void SetPicture(byte[]? data, string? name)
    {
        _picture = data;
        _pictureFromFolder = false;
        if (data is null) SetStatus(PictureDot, PictureStatus, "", "No picture: a placeholder is drawn");
        else SetStatus(PictureDot, PictureStatus, "good", name ?? "Picture loaded");
        PictureClear.IsEnabled = data is not null;
        AfterEdit();
    }

    /// <summary>Remembers the folder of label pictures (or forgets it) and uses it for the ROM that is already chosen.</summary>
    internal async Task SetLabelFolderAsync(string? folder)
    {
        _settings.LabelFolder = folder;
        LabelsClear.IsEnabled = folder is not null;
        if (folder is null) SetStatus(LabelsDot, LabelsStatus, "", "No folder: nothing is looked up");
        else if (!Directory.Exists(folder)) SetStatus(LabelsDot, LabelsStatus, "bad", $"{folder} does not exist");
        else SetStatus(LabelsDot, LabelsStatus, "good", folder);
        await TryLabelFromFolderAsync();
    }

    /// <summary>Uses the picture of the labels folder that matches the ROM, unless the user chose another picture.</summary>
    private async Task TryLabelFromFolderAsync()
    {
        if (_settings.LabelFolder is not { } folder || _romPath is not { } rom || (_picture is not null && !_pictureFromFolder)) return;
        var stem = Path.GetFileNameWithoutExtension(rom);
        // A big folder can take a moment to walk, so it is not walked on the UI thread.
        var found = await Task.Run(() => Labels.Find(folder, stem) ?? Labels.Find(folder, CleanTitle(stem)));
        // The user may have chosen another ROM, another folder or a picture of their own meanwhile.
        if (_romPath != rom || _settings.LabelFolder != folder || (_picture is not null && !_pictureFromFolder)) return;
        if (found is null)
        {
            if (_pictureFromFolder) SetPicture(null, null);
            SetStatus(LabelsDot, LabelsStatus, "warn", $"No picture named like \"{stem}\" in {folder}");
            return;
        }
        try
        {
            SetPicture(await File.ReadAllBytesAsync(found), $"From your folder: {Path.GetFileName(found)}");
            _pictureFromFolder = true;
            SetStatus(LabelsDot, LabelsStatus, "good", $"{Path.GetFileName(found)} (from {folder})");
        }
        catch (IOException e) { SetStatus(LabelsDot, LabelsStatus, "bad", e.Message); }
    }

    private async Task BrowseLabelsAsync()
    {
        var options = new FolderPickerOpenOptions { Title = "Choose the folder with the label pictures", AllowMultiple = false };
        if (_settings.LabelFolder is { } f && Directory.Exists(f)) options.SuggestedStartLocation = await StorageProvider.TryGetFolderFromPathAsync(f);
        var folders = await StorageProvider.OpenFolderPickerAsync(options);
        if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path) await SetLabelFolderAsync(path);
    }

    private async Task DownloadPictureAsync()
    {
        if (_romPath is null) { SetStatus(PictureDot, PictureStatus, "warn", "Choose the ROM first: its name is what is looked up."); return; }
        PictureDownload.IsEnabled = false;
        SetStatus(PictureDot, PictureStatus, "", "Looking it up...");
        try
        {
            var cover = Cartridge.IsChecked == true;
            var data = await Covers.TryDownloadAsync(Http, Mode, Path.GetFileNameWithoutExtension(_romPath), cover);
            if (data is null) SetStatus(PictureDot, PictureStatus, "warn", "Nothing found under that name. Choose a picture yourself.");
            else SetPicture(data, cover ? "Downloaded box art (cropped to the label)" : "Downloaded title screen");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            SetStatus(PictureDot, PictureStatus, "warn", "Could not reach the server. Choose a picture yourself.");
        }
        finally { PictureDownload.IsEnabled = true; }
    }

    // ---- id, validation, preview ---------------------------------------------------------------------------------

    private void ApplyId()
    {
        var auto = IdAuto.IsChecked == true;
        IdBox.IsReadOnly = auto;
        IdBox.Classes.Set("locked", auto);
        if (auto) { _loading = true; IdBox.Text = _romPath is null ? "" : _suggestedId.ToString("X5", CultureInfo.InvariantCulture); _loading = false; }
    }

    private uint? ParsedId()
    {
        var t = IdBox.Text?.Trim() ?? "";
        return t.Length > 0 && uint.TryParse(t, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v) && v <= TitleIds.MaxUnique ? v : null;
    }

    private void AfterEdit(bool suggestOutput = false)
    {
        if (_loading) return;
        var gba = Mode == GameSystem.Gba;
        if (suggestOutput && !_outEdited && _romPath is not null && !string.IsNullOrWhiteSpace(TitleBox.Text))
        {
            _loading = true;
            _autoOut = Path.Combine(_settings.OutputFolder is { } f && Directory.Exists(f) ? f : Path.GetDirectoryName(_romPath)!, SafeFile(TitleBox.Text) + ".cia");
            OutPath.Text = _autoOut;
            _loading = false;
        }

        var problems = new List<string>();
        if (_romPath is null) problems.Add("choose a ROM");
        else if ((gba ? _gba : (object?)_n64) is null) problems.Add("choose a usable ROM");
        if (string.IsNullOrWhiteSpace(TitleBox.Text)) problems.Add("type a name");
        var idBad = IdAuto.IsChecked != true && ParsedId() is null;
        if (idBad) problems.Add("fix the title ID");
        if (string.IsNullOrWhiteSpace(OutPath.Text)) problems.Add("choose where to save");
        TitleError.IsVisible = _titleEdited && string.IsNullOrWhiteSpace(TitleBox.Text);
        TitleError.Text = "Type a name for the HOME Menu.";
        IdError.IsVisible = idBad;
        IdError.Text = $"Use 1 to 5 hexadecimal digits, at most {TitleIds.MaxUnique:X5}.";
        var outBad = !string.IsNullOrWhiteSpace(OutPath.Text) && !OutPath.Text!.EndsWith(".cia", StringComparison.OrdinalIgnoreCase);
        OutError.IsVisible = outBad; OutError.Text = "The file name should end in .cia, or FBI will not list it.";
        BuildButton.IsEnabled = problems.Count == 0 && !_busy;
        BuildHint.Text = problems.Count == 0 ? "" : "To continue: " + string.Join(", ", problems) + ".";
        SchedulePreview();
    }

    private void SchedulePreview()
    {
        _preview?.Cancel();
        _preview = new CancellationTokenSource();
        var ct = _preview.Token;
        var inputs = CurrentArt();
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(250, ct);
                var art = Injection.MakeArt(inputs);
                var icon = new Bitmap(new MemoryStream(Injector.Core.Art.Images.Png(art.Icon)));
                var banner = new Bitmap(new MemoryStream(Injector.Core.Art.Images.Png(art.BannerPreview)));
                var scene = BannerAnimator.TryLoad(art.Banner); // the 3D banner to animate; null keeps the flat picture
                var caption = inputs.Title;
                art.Dispose();
                if (!ct.IsCancellationRequested)
                    await Dispatcher.UIThread.InvokeAsync(() => { IconPreview.Source = icon; BannerPreview.Source = banner; IconCaption.Text = caption; _animator.SetScene(scene); });
                else scene?.Dispose();
            }
            catch (OperationCanceledException) { }
            catch (InjectorException e)
            {
                await Dispatcher.UIThread.InvokeAsync(() => { _animator.SetScene(null); SetStatus(PictureDot, PictureStatus, "bad", e.Message); });
            }
        });
    }

    private Injection.ArtInputs CurrentArt() => new()
    {
        System = Mode, Title = string.IsNullOrWhiteSpace(TitleBox.Text) ? "Game name" : TitleBox.Text!.Trim(),
        Picture = _picture, Year = string.IsNullOrWhiteSpace(YearBox.Text) ? null : YearBox.Text!.Trim(),
        Cartridge = Cartridge.IsChecked == true,
    };

    // ---- build ---------------------------------------------------------------------------------------------------

    /// <summary>Runs the job with what the form says and shows the outcome. Returns the result, or <c>null</c> after an error.</summary>
    internal async Task<InjectionResult?> BuildAsync()
    {
        _busy = true; BuildButton.IsEnabled = false; Busy.IsVisible = true; ShowButton.IsVisible = false;
        ResultText.Text = ""; ResultText.Classes.Set("bad", false); ResultText.Classes.Set("good", false); NotesList.ItemsSource = null; LogBox.Text = "";
        var log = new Progress<string>(m => LogBox.Text += m + "\n");
        var id = IdAuto.IsChecked == true ? (uint?)null : ParsedId();
        var title = TitleBox.Text!.Trim();
        var year = string.IsNullOrWhiteSpace(YearBox.Text) ? null : YearBox.Text!.Trim();
        try
        {
            // Everything is read from the controls here, on the UI thread; the worker only gets plain values.
            Func<InjectionResult> job;
            if (Mode == GameSystem.Gba)
            {
                var req = new GbaRequest
                {
                    RomPath = _romPath!, OutputPath = OutPath.Text!.Trim(), Title = title, UniqueId = id,
                    Save = ChosenSave, Picture = _picture, Year = year, Cartridge = Cartridge.IsChecked == true,
                };
                job = () => Injection.RunGba(req, log);
            }
            else
            {
                var req = new N64Request
                {
                    RomPath = _romPath!, OutputPath = OutPath.Text!.Trim(), Title = title, UniqueId = id,
                    Settings = SettingsBox.Text is { Length: > 0 } s && s != _defaultSettings ? s.Replace("\r\n", "\n") : null,
                    Picture = _picture, Year = year,
                    Cartridge = Cartridge.IsChecked == true,
                };
                job = () => Injection.RunN64(req, log);
            }
            var result = await Task.Run(job);
            _lastResult = result.Path;
            _settings.OutputFolder = Path.GetDirectoryName(result.Path);
            _settings.Save();
            ResultText.Text = $"Done: {Path.GetFileName(result.Path)} ({result.Bytes / 1024.0 / 1024.0:0.#} MiB, title ID {result.UniqueId:X5})";
            ResultText.Classes.Set("good", true);
            NotesList.ItemsSource = result.Notes.Select(n => new TextBlock { Text = "• " + n, Classes = { "sub", "warn" } }).ToList();
            ShowButton.IsVisible = true;
            return result;
        }
        catch (InjectorException e)
        {
            ResultText.Text = e.Message;
            ResultText.Classes.Set("bad", true);
            return null;
        }
        finally
        {
            _busy = false; Busy.IsVisible = false;
            AfterEdit();
        }
    }

    private void RevealResult()
    {
        if (_lastResult is null) return;
        try
        {
            if (OperatingSystem.IsMacOS()) Process.Start("open", ["-R", _lastResult]);
            else if (OperatingSystem.IsWindows()) Process.Start("explorer.exe", $"/select,\"{_lastResult}\"");
            else Process.Start("xdg-open", Path.GetDirectoryName(_lastResult)!);
        }
        catch (Exception e) when (e is IOException or System.ComponentModel.Win32Exception) { ResultText.Text = "Could not open the folder: " + e.Message; }
    }

    // ---- hooks for the self-test ---------------------------------------------------------------------------------

    internal void Pick(GameSystem system) { if (system == GameSystem.N64) ModeN64.IsChecked = true; else ModeGba.IsChecked = true; }
    internal void SetTitle(string t) { TitleBox.Text = t; _titleEdited = t != _autoTitle; }
    internal void SetOutput(string p) { OutPath.Text = p; _outEdited = p != _autoOut; }
    internal string TitleValue => TitleBox.Text ?? "";
    internal bool CanBuild => BuildButton.IsEnabled;
    internal string Hint => BuildHint.Text ?? "";
    internal string RomStatusText => RomStatus.Text ?? "";
    internal string SettingsValue => SettingsBox.Text ?? "";
    internal void SetSettings(string t) => SettingsBox.Text = t;
    internal bool UsePicture(byte[] data) { SetPicture(data, "test"); return _picture is not null; }
    internal void ClearPicture() => SetPicture(null, null);
    internal void SetCartridge(bool on) => Cartridge.IsChecked = on;
    internal bool PictureFromFolder => _picture is not null && _pictureFromFolder;
    internal Task UseLabelFolderAsync(string? folder) => SetLabelFolderAsync(folder);
    internal bool IconShown => IconPreview.Source is not null && BannerPreview.Source is not null;
}
