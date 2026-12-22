using System.Collections;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Shell;
using Audio2MP3.Core;
using Microsoft.Win32;

namespace Audio2MP3;

public partial class MainWindow : Window
{
    private static Loc L => Loc.Instance;

    private readonly ObservableCollection<AudioItem> _items = new();
    private readonly ObservableCollection<LogLine> _logLines = new();
    private readonly ICollectionView _view;
    private readonly ICollectionView _logView;

    private FfmpegTools? _tools;
    private CancellationTokenSource? _cts;
    private bool _loading = true;
    private bool _running;
    private bool _stopping;
    private int _runTotal;
    private List<AudioItem> _runItems = new();
    private string? _lastOutputFolder;
    private UndoRecord? _undo;
    private static readonly string UndoFile = Path.Combine(AppSettings.Folder, "lastrun.json");
    private Func<string> _statusText = () => "";
    private string _sortProperty = "";
    private ListSortDirection _sortDirection = ListSortDirection.Ascending;

    public MainWindow()
    {
        InitializeComponent();
        var s = App.Settings;

        Width = Math.Clamp(s.WindowWidth, MinWidth, SystemParameters.WorkArea.Width);
        Height = Math.Clamp(s.WindowHeight, MinHeight, SystemParameters.WorkArea.Height);

        LstFiles.ItemsSource = _items;
        _view = CollectionViewSource.GetDefaultView(_items);
        LstLog.ItemsSource = _logLines;
        _logView = CollectionViewSource.GetDefaultView(_logLines);
        _logView.Filter = o => ChkErrorsOnly.IsChecked != true || ((LogLine)o).IsError;

        ChipsList.ItemsSource = Formats.Extensions.Select(e => e.TrimStart('.').ToUpperInvariant()).ToList();

        CmbLanguage.ItemsSource = Loc.Languages.Select(l => new Choice(l.Code, null, l.Name)).ToList();
        CmbTheme.ItemsSource = new[] { new Choice("dark", "theme_dark"), new Choice("light", "theme_light") };
        CmbQuality.ItemsSource = new[]
        {
            new Choice("128k", null, "128 kbps"), new Choice("192k", null, "192 kbps"),
            new Choice("256k", null, "256 kbps"), new Choice("320k", null, "320 kbps"),
            new Choice("V0", null, "VBR V0 (≈245 kbps)"), new Choice("V2", null, "VBR V2 (≈190 kbps)"),
        };
        CmbExisting.ItemsSource = new[] { new Choice("skip", "ex_skip"), new Choice("rename", "ex_rename"), new Choice("overwrite", "ex_overwrite") };
        CmbParallel.ItemsSource = Enumerable.Range(1, 4).Select(n => new Choice(n.ToString(), null, n.ToString())).ToList();

        Select(CmbLanguage, L.Code);
        Select(CmbTheme, s.Theme);
        Select(CmbQuality, s.Quality);
        Select(CmbExisting, s.Existing);
        Select(CmbParallel, s.Parallel.ToString());
        RadSame.IsChecked = s.OutputMode != "other";
        RadOther.IsChecked = s.OutputMode == "other";
        TxtOutFolder.Text = s.OutputFolder;
        ChkKeep.IsChecked = s.KeepStructure;
        ChkSub.IsChecked = s.IncludeSubfolders;
        LogPanel.Visibility = s.LogVisible ? Visibility.Visible : Visibility.Collapsed;

        _tools = FfmpegTools.Locate(s.FfmpegPath);
        BannerFfmpeg.Visibility = _tools == null ? Visibility.Visible : Visibility.Collapsed;

        L.PropertyChanged += (_, _) => RefreshTexts();
        AppLog.Written += line => Dispatcher.BeginInvoke(() => AddLogLine(line));
        SourceInitialized += (_, _) => NativeMethods.SetDarkTitleBar(new WindowInteropHelper(this).Handle, App.Settings.Theme == "dark");

        _undo = UndoRun.Load(UndoFile);
        BtnUndo.Visibility = _undo != null ? Visibility.Visible : Visibility.Collapsed;

        _loading = false;
        UpdateEnabled();
        SetStatus(() => L["ready"]);
        RefreshTexts();
        UpdateListState();
        AppLog.Write(_tools == null ? "ffmpeg: not found" : "ffmpeg: " + _tools.Ffmpeg);
    }

    // ---------------------------------------------------------------- settings

    private static void Select(ComboBox box, string value)
    {
        var choices = box.ItemsSource.Cast<Choice>().ToList();
        box.SelectedItem = choices.FirstOrDefault(c => c.Value == value) ?? choices[0];
    }

    private static string? Val(ComboBox box) => (box.SelectedItem as Choice)?.Value;

    private void Setting_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        ReadUi();
        UpdateEnabled();
    }

    private void TxtOutFolder_Changed(object sender, TextChangedEventArgs e)
    {
        if (!_loading) ReadUi();
    }

    private void ReadUi()
    {
        var s = App.Settings;
        s.Quality = Val(CmbQuality) ?? "320k";
        s.Existing = Val(CmbExisting) ?? "skip";
        s.Parallel = int.TryParse(Val(CmbParallel), out var n) ? n : 1;
        s.OutputMode = RadOther.IsChecked == true ? "other" : "same";
        s.OutputFolder = TxtOutFolder.Text;
        s.KeepStructure = ChkKeep.IsChecked == true;
        s.IncludeSubfolders = ChkSub.IsChecked == true;
        s.Save();
    }

    private void UpdateEnabled()
    {
        var other = RadOther.IsChecked == true;
        TxtOutFolder.IsEnabled = other;
        BtnBrowse.IsEnabled = other;
        ChkKeep.IsEnabled = other;
    }

    private void CmbLanguage_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || Val(CmbLanguage) is not { } code) return;
        App.Settings.Language = code;
        App.Settings.Save();
        L.SetLanguage(code);
    }

    private void CmbTheme_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || Val(CmbTheme) is not { } theme) return;
        App.Settings.Theme = theme;
        App.Settings.Save();
        App.ApplyTheme(theme);
        NativeMethods.SetDarkTitleBar(new WindowInteropHelper(this).Handle, theme == "dark");
    }

    // ---------------------------------------------------------------- texts

    private void SetStatus(Func<string> text, string brushKey = "MutedFg")
    {
        _statusText = text;
        TxtStatus.Text = text();
        TxtStatus.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
    }

    private void RefreshTexts()
    {
        BtnConvert.Content = _running ? (_stopping ? L["stopping"] : L["stop"]) : L["convert"];
        BtnLog.Content = (LogPanel.Visibility == Visibility.Visible ? "▾ " : "▸ ") + L["log"];
        var version = typeof(MainWindow).Assembly.GetName().Version?.ToString(3) ?? "";
        TxtFooter.Text = $"{L["credits"]}  ·  v{version}";
        TxtStatus.Text = _statusText();
        UpdateListState();
        foreach (var item in _items) item.RefreshLanguage();
    }

    private void UpdateListState()
    {
        DropHint.Visibility = _items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        var total = AudioItem.FormatSize(_items.Sum(i => i.SizeBytes));
        TxtCount.Text = _items.Count switch
        {
            0 => "",
            1 => L.F("files_count_one", total),
            var n => L.F("files_count", n, total),
        };
    }

    // ---------------------------------------------------------------- adding files

    private async void BtnAddFiles_Click(object sender, RoutedEventArgs e)
    {
        var pattern = Formats.DialogPattern;
        var dialog = new OpenFileDialog
        {
            Multiselect = true,
            Title = L["select_files_title"],
            Filter = $"{L["audio_files"]}|{pattern}|{L["all_files"]}|*.*",
        };
        if (dialog.ShowDialog(this) == true) await AddPathsAsync(dialog.FileNames);
    }

    private async void BtnAddFolders_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Multiselect = true, Title = L["select_folders_title"] };
        if (dialog.ShowDialog(this) == true) await AddPathsAsync(dialog.FolderNames);
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = !_running && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void Window_Drop(object sender, DragEventArgs e)
    {
        if (!_running && e.Data.GetData(DataFormats.FileDrop) is string[] paths) await AddPathsAsync(paths);
    }

    /// <summary>Adds files and/or folders (also used for command-line arguments / "Send to").</summary>
    public async Task AddPathsAsync(IEnumerable<string> paths)
    {
        if (_running) return;
        var list = paths.ToList();
        if (list.Count == 0) return;
        var include = ChkSub.IsChecked == true;
        var existing = _items.Select(i => i.Source).ToList();

        ScanResult scan;
        try
        {
            scan = await Task.Run(() => FileScanner.Scan(list, include, existing));
        }
        catch (Exception ex)
        {
            AppLog.Write(ex.Message, true);
            return;
        }

        foreach (var file in scan.Files) _items.Add(new AudioItem(file.FullPath, file.RelativeDir, file.SizeBytes));
        if (scan.Files.Count > 0) AppLog.Write(L.F("log_added_files", scan.Files.Count));
        foreach (var folder in scan.EmptyFolders) AppLog.Write(L.F("log_empty_folder", folder));
        if (scan.Duplicates > 0) AppLog.Write(L.F("log_dups", scan.Duplicates));
        if (scan.Unsupported > 0) AppLog.Write(L.F("log_unsupported", scan.Unsupported));
        UpdateListState();
        if (_items.Count > 0 && !_running) SetStatus(() => L["ready"]);
    }

    // ---------------------------------------------------------------- list actions

    private void BtnRemove_Click(object sender, RoutedEventArgs e) => RemoveSelected();

    private void LstFiles_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Delete) RemoveSelected();
    }

    private void RemoveSelected()
    {
        if (_running) return;
        foreach (var item in LstFiles.SelectedItems.Cast<AudioItem>().ToList()) _items.Remove(item);
        UpdateListState();
    }

    private void BtnRemoveDone_Click(object sender, RoutedEventArgs e)
    {
        if (_running) return;
        foreach (var item in _items.Where(i => i.State is ItemState.Done or ItemState.Skipped).ToList()) _items.Remove(item);
        UpdateListState();
    }

    private void BtnClear_Click(object sender, RoutedEventArgs e)
    {
        if (_running) return;
        _items.Clear();
        ProgressMain.Value = 0;
        TxtProgress.Text = "";
        BtnOpenFolder.Visibility = Visibility.Collapsed;
        TaskbarInfo.ProgressState = TaskbarItemProgressState.None;
        SetStatus(() => L["ready"]);
        UpdateListState();
    }

    private void Header_Click(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not GridViewColumnHeader { Column: { } column, Role: not GridViewColumnHeaderRole.Padding }) return;
        var property =
            column == ColName ? nameof(AudioItem.Name) :
            column == ColFormat ? nameof(AudioItem.Ext) :
            column == ColSize ? nameof(AudioItem.SizeBytes) :
            column == ColFolder ? nameof(AudioItem.FolderPath) : nameof(AudioItem.State);
        _sortDirection = property == _sortProperty && _sortDirection == ListSortDirection.Ascending
            ? ListSortDirection.Descending : ListSortDirection.Ascending;
        _sortProperty = property;
        if (_view is ListCollectionView lcv) lcv.CustomSort = new ItemComparer(property, _sortDirection);
    }

    private sealed class ItemComparer : IComparer
    {
        private readonly string _property;
        private readonly int _sign;
        private static readonly FileScanner.NaturalComparer Natural = new();

        public ItemComparer(string property, ListSortDirection direction)
        {
            _property = property;
            _sign = direction == ListSortDirection.Ascending ? 1 : -1;
        }

        public int Compare(object? x, object? y)
        {
            var a = (AudioItem)x!;
            var b = (AudioItem)y!;
            var result = _property switch
            {
                nameof(AudioItem.Name) => Natural.Compare(a.Name, b.Name),
                nameof(AudioItem.FolderPath) => Natural.Compare(a.FolderPath, b.FolderPath),
                nameof(AudioItem.Ext) => string.Compare(a.Ext, b.Ext, StringComparison.OrdinalIgnoreCase),
                nameof(AudioItem.SizeBytes) => a.SizeBytes.CompareTo(b.SizeBytes),
                _ => a.State.CompareTo(b.State),
            };
            return result * _sign;
        }
    }

    // ---------------------------------------------------------------- output folder / ffmpeg

    private void BtnBrowse_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = L["select_output_title"] };
        if (!string.IsNullOrWhiteSpace(TxtOutFolder.Text) && Directory.Exists(TxtOutFolder.Text))
            dialog.InitialDirectory = TxtOutFolder.Text;
        if (dialog.ShowDialog(this) == true) TxtOutFolder.Text = dialog.FolderName;
    }

    private void BtnChooseFfmpeg_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = L["choose_ffmpeg_title"], Filter = "ffmpeg.exe|ffmpeg.exe" };
        if (dialog.ShowDialog(this) != true) return;
        var tools = FfmpegTools.Locate(dialog.FileName);
        if (tools == null) return;
        _tools = tools;
        App.Settings.FfmpegPath = dialog.FileName;
        App.Settings.Save();
        BannerFfmpeg.Visibility = Visibility.Collapsed;
        AppLog.Write("ffmpeg: " + tools.Ffmpeg);
    }

    // ---------------------------------------------------------------- conversion

    private BatchOptions? ReadOptions()
    {
        var options = new BatchOptions
        {
            Mode = RadOther.IsChecked == true ? OutputMode.OtherFolder : OutputMode.SameFolder,
            KeepStructure = ChkKeep.IsChecked == true,
            Existing = Val(CmbExisting) switch
            {
                "rename" => ExistingPolicy.Rename,
                "overwrite" => ExistingPolicy.Overwrite,
                _ => ExistingPolicy.Skip,
            },
            Quality = Val(CmbQuality) ?? "320k",
            Parallel = int.TryParse(Val(CmbParallel), out var n) ? n : 1,
        };
        if (options.Mode == OutputMode.OtherFolder)
        {
            try
            {
                var text = TxtOutFolder.Text.Trim().Trim('"');
                if (text.Length == 0) throw new ArgumentException();
                options.OutputFolder = Path.GetFullPath(text);
            }
            catch (Exception)
            {
                return null;
            }
        }
        return options;
    }

    private async void BtnConvert_Click(object sender, RoutedEventArgs e)
    {
        if (_running)
        {
            _stopping = true;
            BtnConvert.IsEnabled = false;
            BtnConvert.Content = L["stopping"];
            _cts?.Cancel();
            return;
        }

        if (_tools == null)
        {
            BannerFfmpeg.Visibility = Visibility.Visible;
            return;
        }
        var list = _view.Cast<AudioItem>().ToList();
        if (list.Count == 0)
        {
            SetStatus(() => L["add_first"], "WarnBrush");
            return;
        }
        var options = ReadOptions();
        if (options == null)
        {
            SetStatus(() => L["choose_output_first"], "WarnBrush");
            TxtOutFolder.Focus();
            return;
        }
        if (options.Existing == ExistingPolicy.Overwrite)
        {
            var overwrites = OutputPlanner.PlanAll(list, options).Count(p => p.Action == OutputAction.Overwrite);
            if (overwrites > 0 && MessageBox.Show(this, L.F("confirm_overwrite_msg", overwrites), L["confirm_overwrite_title"],
                    MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;
        }

        _runItems = list;
        _runTotal = list.Count;
        _lastOutputFolder = null;
        _stopping = false;
        _cts = new CancellationTokenSource();
        SetRunning(true);
        SetStatus(() => L["working"], "AccentBrush");
        UpdateProgress(0);

        BatchSummary? summary = null;
        var tools = _tools;
        var token = _cts.Token;
        try
        {
            summary = await Task.Run(() => BatchRunner.RunAsync(
                tools, list, options,
                fraction => Dispatcher.BeginInvoke(() => UpdateProgress(fraction)),
                ev => Dispatcher.BeginInvoke(() => HandleLog(ev)),
                token));
        }
        catch (Exception ex)
        {
            AppLog.Write(ex.Message, true);
        }
        finally
        {
            SetRunning(false);
        }

        if (summary == null) return;
        _lastOutputFolder = summary.FirstOutputFolder;
        var key = summary.WasCancelled ? "stopped" : "finished";
        SetStatus(() => L.F(key, summary.Converted, summary.Skipped, summary.Failed),
            summary.Failed > 0 ? "DangerBrush" : summary.WasCancelled ? "WarnBrush" : "SuccessBrush");
        BtnOpenFolder.Visibility = _lastOutputFolder != null ? Visibility.Visible : Visibility.Collapsed;
        // remember what this run created so it can be undone; a run that created nothing keeps the previous record
        if (UndoRun.Build(list) is { } record)
        {
            _undo = record;
            UndoRun.Save(record, UndoFile);
        }
        BtnUndo.Visibility = _undo != null ? Visibility.Visible : Visibility.Collapsed;
        TaskbarInfo.ProgressState = summary.Failed > 0 ? TaskbarItemProgressState.Error : TaskbarItemProgressState.None;
        if (summary.Failed > 0) TaskbarInfo.ProgressValue = 1;
        if (!IsActive) NativeMethods.FlashTaskbar(new WindowInteropHelper(this).Handle);
    }

    private void SetRunning(bool running)
    {
        _running = running;
        ToolbarPanel.IsEnabled = !running;
        OptionsPanel.IsEnabled = !running;
        BtnConvert.IsEnabled = true;
        BtnConvert.Style = (Style)FindResource(running ? "DangerButton" : "PrimaryButton");
        BtnConvert.Content = running ? L["stop"] : L["convert"];
        if (running)
        {
            BtnOpenFolder.Visibility = Visibility.Collapsed;
            BtnUndo.Visibility = Visibility.Collapsed;
            TaskbarInfo.ProgressState = TaskbarItemProgressState.Normal;
            TaskbarInfo.ProgressValue = 0;
        }
    }

    private void UpdateProgress(double fraction)
    {
        ProgressMain.Value = fraction * 100;
        TaskbarInfo.ProgressValue = fraction;
        var done = _runItems.Count(i => i.State is ItemState.Done or ItemState.Skipped or ItemState.Failed);
        TxtProgress.Text = L.F("progress", done, _runTotal);
    }

    private void HandleLog(LogEvent e)
    {
        var item = e.Item;
        switch (e.Kind)
        {
            case LogKind.BatchStart when e.Plan is { } p:
                AppLog.Write(L.F("log_start", p.Total, e.Quality ?? "", p.Skipped, p.Renamed, p.Overwritten));
                break;
            case LogKind.ItemStart when item != null:
                AppLog.Write(L.F("log_item", item.Number, _runTotal, Path.GetFileName(item.Source), Path.GetFileName(item.OutputPath ?? "")));
                break;
            case LogKind.ItemDone when item != null:
                var parts = new List<string>();
                if (item.Probe is { } probe)
                {
                    parts.Add(probe.AudioCodec + (probe.AudioLanguage != null ? " " + probe.AudioLanguage : ""));
                    if (probe.AudioCount > 1) parts.Add(L.F("log_track", probe.AudioOrdinal, probe.AudioCount));
                    if (probe.CoverStreamIndex != null) parts.Add(L["log_cover"]);
                }
                AppLog.Write(L.F("log_done", item.OutputBytes / 1048576.0, string.Join(", ", parts)));
                break;
            case LogKind.ItemSkipped when item != null:
                AppLog.Write(L.F("log_skipped", Path.GetFileName(item.OutputPath ?? item.Source)));
                break;
            case LogKind.ItemFailed when item != null:
                AppLog.Write(L.F("log_failed", Path.GetFileName(item.Source), ((AudioItem)item).ErrorText(brief: false).Replace("\n", " — ")), true);
                break;
            case LogKind.ItemCancelled when item != null:
                AppLog.Write(L.F("log_cancelled", Path.GetFileName(item.Source)));
                break;
            case LogKind.BatchEnd when e.Summary is { } s:
                AppLog.Write(L.F(s.WasCancelled ? "log_end_stopped" : "log_end", s.Converted, s.Skipped, s.Failed));
                break;
        }
    }

    private void BtnUndo_Click(object sender, RoutedEventArgs e)
    {
        if (_running || _undo == null) return;
        var message = L.F("undo_msg", _undo.Created.Count) + (_undo.Overwritten > 0 ? L.F("undo_note", _undo.Overwritten) : "");
        if (MessageBox.Show(this, message, L["undo_title"], MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        var result = UndoRun.Apply(_undo, path =>
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(path,
                Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin));

        // items whose MP3 is gone can be converted again
        foreach (var item in _items.Where(i => i.OutputPath != null && result.RemovedPaths.Contains(i.OutputPath)))
            item.Reset();
        var skipped = result.Changed + result.Missing;
        AppLog.Write(L.F("log_undo", result.Removed, skipped));
        SetStatus(() => L.F("undo_done", result.Removed, skipped), skipped > 0 ? "WarnBrush" : "SuccessBrush");
        ProgressMain.Value = 0;
        TxtProgress.Text = "";
        TaskbarInfo.ProgressState = TaskbarItemProgressState.None;
        _undo = null;
        UndoRun.Save(null, UndoFile);
        BtnUndo.Visibility = Visibility.Collapsed;
        BtnOpenFolder.Visibility = Visibility.Collapsed;
    }

    private void BtnOpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (_lastOutputFolder == null || !Directory.Exists(_lastOutputFolder)) return;
        Process.Start(new ProcessStartInfo(_lastOutputFolder) { UseShellExecute = true });
    }

    // ---------------------------------------------------------------- log panel

    private void AddLogLine(LogLine line)
    {
        _logLines.Add(line);
        while (_logLines.Count > 3000) _logLines.RemoveAt(0);
        if (LogPanel.Visibility == Visibility.Visible && LstLog.Items.Count > 0)
            LstLog.ScrollIntoView(LstLog.Items[^1]);
    }

    private void BtnLog_Click(object sender, RoutedEventArgs e)
    {
        var show = LogPanel.Visibility != Visibility.Visible;
        LogPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        // let the window grow/shrink with the panel so the file list keeps its size
        const double logPanelHeight = 150;
        if (WindowState == WindowState.Normal)
            Height = Math.Clamp(Height + (show ? logPanelHeight : -logPanelHeight), MinHeight, SystemParameters.WorkArea.Height);
        App.Settings.LogVisible = show;
        App.Settings.Save();
        RefreshTexts();
        if (show && LstLog.Items.Count > 0) LstLog.ScrollIntoView(LstLog.Items[^1]);
    }

    private void ChkErrorsOnly_Click(object sender, RoutedEventArgs e) => _logView.Refresh();

    private void BtnCopyLog_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(string.Join(Environment.NewLine, _logView.Cast<LogLine>().Select(l => l.Display)));
        }
        catch (Exception) { /* clipboard busy */ }
    }

    private void BtnOpenLog_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (File.Exists(AppLog.FilePath))
                Process.Start(new ProcessStartInfo(AppLog.FilePath) { UseShellExecute = true });
            else
                Process.Start(new ProcessStartInfo(AppSettings.Folder) { UseShellExecute = true });
        }
        catch (Exception) { }
    }

    // ---------------------------------------------------------------- about / closing

    private async void BtnAbout_Click(object sender, RoutedEventArgs e)
    {
        var ffmpeg = _tools == null ? "-" : await _tools.GetVersionAsync();
        var version = typeof(MainWindow).Assembly.GetName().Version?.ToString(3) ?? "";
        var formats = string.Join(", ", Formats.Extensions.Select(x => x.TrimStart('.').ToUpperInvariant()));
        MessageBox.Show(this, L.F("about_text", version, formats, ffmpeg), L["about_title"], MessageBoxButton.OK, MessageBoxImage.Information);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_running)
        {
            var answer = MessageBox.Show(this, L["confirm_close_msg"], L["confirm_close_title"],
                MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes)
            {
                e.Cancel = true;
                return;
            }
            _cts?.Cancel();
        }
        if (WindowState == WindowState.Normal)
        {
            App.Settings.WindowWidth = Width;
            App.Settings.WindowHeight = Height;
        }
        App.Settings.Save();
        base.OnClosing(e);
    }
}
