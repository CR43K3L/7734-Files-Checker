using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Files7734.App;

/// <summary>Clips de jeux : dossiers des logiciels d'enregistrement et compression avec ffmpeg.</summary>
public partial class MainWindow
{
    private const string FfmpegUrl = "https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/ffmpeg-master-latest-win64-gpl.zip";
    private static string ToolsDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "7734FilesChecker", "outils");
    private bool _compressing;
    private string? _clipEncoder;

    /// <summary>Dossiers choisis dans OBS, NVIDIA (ShadowPlay / NVIDIA App) et Medal.</summary>
    private static List<string> RecorderFolders()
    {
        var dirs = new List<string>();
        try
        {
            string profiles = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "obs-studio", "basic", "profiles");
            if (Directory.Exists(profiles))
                foreach (var ini in Directory.EnumerateFiles(profiles, "basic.ini", SearchOption.AllDirectories))
                    dirs.AddRange(ClipCompressor.ObsFolders(File.ReadAllText(ini)));
        }
        catch (Exception) { }
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\NVIDIA Corporation\Global\ShadowPlay\NVSPCAPS");
            if (ClipCompressor.DecodeUtf16Path(key?.GetValue("DefaultPathW") as byte[]) is string nv) dirs.Add(nv);
        }
        catch (Exception) { }
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
            dirs.Add(Path.Combine(drive.RootDirectory.FullName, "Medal"));
        return dirs.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static string? FindFfmpeg()
    {
        string mine = Path.Combine(ToolsDir, "ffmpeg.exe");
        if (File.Exists(mine)) return mine;
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            try { string f = Path.Combine(dir.Trim('"'), "ffmpeg.exe"); if (File.Exists(f)) return f; } catch (Exception) { }
        }
        return null;
    }

    /// <summary>ffmpeg, téléchargé une seule fois (avec l'accord de l'utilisateur) dans le dossier de l'app.</summary>
    private async Task<string?> EnsureFfmpeg()
    {
        if (FindFfmpeg() is string found) return found;
        if (!Ask("Pour compresser les clips, l'app utilise ffmpeg, l'outil vidéo gratuit que tout le monde utilise (OBS, Medal…).\n\n" +
                 "Il faut le télécharger une seule fois (environ 200 Mo, depuis GitHub). Le télécharger maintenant ?")) return null;
        var (win, status, bar, close) = ProgressDialog("Téléchargement de ffmpeg");
        win.Show();
        string zip = Path.Combine(Path.GetTempPath(), "7734-ffmpeg.zip");
        try
        {
            using (var http = NewClient(TimeSpan.FromMinutes(30)))
            using (var response = await http.GetAsync(FfmpegUrl, HttpCompletionOption.ResponseHeadersRead))
            {
                response.EnsureSuccessStatusCode();
                long total = response.Content.Headers.ContentLength ?? 0;
                await using var input = await response.Content.ReadAsStreamAsync();
                await using var output = File.Create(zip);
                var buffer = new byte[1 << 20];
                long done = 0;
                int n;
                bar.IsIndeterminate = total <= 0;
                while ((n = await input.ReadAsync(buffer)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, n));
                    done += n;
                    if (total > 0) bar.Value = (double)done / total;
                    status.Text = total > 0 ? $"{ByteSize.Format(done)} sur {ByteSize.Format(total)}" : ByteSize.Format(done);
                }
            }
            status.Text = "Installation…";
            bar.IsIndeterminate = true;
            string exe = Path.Combine(ToolsDir, "ffmpeg.exe");
            await Task.Run(() =>
            {
                Directory.CreateDirectory(ToolsDir);
                using var archive = ZipFile.OpenRead(zip);
                var entry = archive.Entries.FirstOrDefault(e => e.FullName.EndsWith("/bin/ffmpeg.exe", StringComparison.OrdinalIgnoreCase))
                            ?? throw new IOException("ffmpeg.exe introuvable dans le téléchargement.");
                entry.ExtractToFile(exe + ".tmp", true);
                File.Move(exe + ".tmp", exe, true);
            });
            close();
            return exe;
        }
        catch (Exception ex)
        {
            close();
            MessageBox.Show(this, "Le téléchargement de ffmpeg n'a pas abouti : " + ex.Message, "7734 Files Checker", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }
        finally { try { File.Delete(zip); } catch (Exception) { } }
    }

    private async void CapsCompress_Click(object sender, RoutedEventArgs e)
    {
        if (_compressing || !_caps.TryGetValue("clips", out var rows)) return;
        var sel = rows.Where(r => r.IsChecked && File.Exists(r.File.FullName)).ToList();
        if (sel.Count == 0) return;
        if (!Ask($"Compresser {sel.Count} clip{(sel.Count > 1 ? "s" : "")} ({ByteSize.Format(sel.Sum(r => r.Size))}) ?\n\n" +
                 "La qualité reste quasiment la même à l'œil, la taille baisse souvent de moitié ou plus. " +
                 "L'original part à la corbeille seulement si le clip compressé est au moins 20 % plus petit. Ça peut prendre un moment : tu peux continuer à utiliser ton PC.")) return;
        if (await EnsureFfmpeg() is not string ffmpeg) return;

        _compressing = true;
        UpdateCapsButtons();
        var (win, status, bar, close) = ProgressDialog("Compression des clips");
        var cts = new CancellationTokenSource();
        var stop = new Button { Content = "Arrêter", Style = (Style)FindResource("PlainButton"), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        stop.Click += (_, _) => { cts.Cancel(); stop.IsEnabled = false; stop.Content = "Arrêt…"; };
        ((StackPanel)win.Content).Children.Add(stop);
        win.Show();
        bar.IsIndeterminate = false;

        long before = 0, after = 0;
        int ok = 0, kept = 0, failed = 0;
        var replaced = new List<string>();
        try
        {
            for (int i = 0; i < sel.Count && !cts.IsCancellationRequested; i++)
            {
                var row = sel[i];
                string label = $"Clip {i + 1} sur {sel.Count} : {row.Name}";
                status.Text = label;
                bar.Value = 0;
                var result = await CompressClip(ffmpeg, row.File.FullName, f => { bar.Value = f; status.Text = $"{label} · {f:P0}"; }, cts.Token);
                switch (result)
                {
                    case (true, long newSize):
                        ok++;
                        before += row.Size;
                        after += newSize;
                        replaced.Add(row.File.FullName);
                        break;
                    case (false, 0): kept++; break; // pas assez de gain : l'original est gardé tel quel
                    default: if (!cts.IsCancellationRequested) failed++; break;
                }
            }
        }
        finally
        {
            close();
            _compressing = false;
        }

        string msg = ok > 0
            ? $"{ok} clip{(ok > 1 ? "s" : "")} compressé{(ok > 1 ? "s" : "")} : {ByteSize.Format(before)} → {ByteSize.Format(after)} ({ByteSize.Format(before - after)} gagnés).\n\nLes originaux sont dans la corbeille : vide-la pour récupérer la place."
            : "Aucun clip n'a été remplacé.";
        if (kept > 0) msg += $"\n\n{kept} clip{(kept > 1 ? "s étaient" : " était")} déjà bien compressé{(kept > 1 ? "s" : "")} : gardé{(kept > 1 ? "s" : "")} tel{(kept > 1 ? "s" : "")} quel{(kept > 1 ? "s" : "")}.";
        if (failed > 0) msg += $"\n\n{failed} clip{(failed > 1 ? "s n'ont" : " n'a")} pas pu être compressé{(failed > 1 ? "s" : "")} (fichier ouvert ou abîmé ?). Rien n'a été touché.";
        if (cts.IsCancellationRequested) msg += "\n\nCompression arrêtée : les clips pas encore traités n'ont pas été touchés.";
        MessageBox.Show(this, msg, "7734 Files Checker", MessageBoxButton.OK, MessageBoxImage.Information);
        StatusText.Text = ok > 0 ? $"{ok} clip(s) compressé(s) · {ByteSize.Format(before - after)} gagnés après avoir vidé la corbeille." : "Compression terminée.";
        RemovePathsFromResult(replaced);
        LoadCaptures();
    }

    /// <summary>
    /// Compresse un clip. Renvoie (true, nouvelle taille) s'il a été remplacé, (false, 0) si le gain était trop faible
    /// (original gardé), (false, -1) en cas d'échec ou d'arrêt (original gardé).
    /// </summary>
    private async Task<(bool Replaced, long Size)> CompressClip(string ffmpeg, string input, Action<double> progress, CancellationToken token)
    {
        string temp = ClipCompressor.TempOutput(input);
        var encoders = _clipEncoder != null ? new[] { _clipEncoder } : ClipCompressor.Encoders;
        foreach (var encoder in encoders)
        {
            bool done = await RunFfmpeg(ffmpeg, ClipCompressor.Args(input, temp, encoder), progress, token);
            if (token.IsCancellationRequested) { TryDelete(temp); return (false, -1); }
            if (!done || !File.Exists(temp) || new FileInfo(temp).Length < 1024) { TryDelete(temp); continue; }
            _clipEncoder = encoder; // cet encodeur marche sur ce PC : on le garde pour les clips suivants

            var original = new FileInfo(input);
            long size = new FileInfo(temp).Length;
            if (!ClipCompressor.WorthKeeping(original.Length, size)) { TryDelete(temp); return (false, 0); }
            try
            {
                File.SetCreationTimeUtc(temp, original.CreationTimeUtc);
                File.SetLastWriteTimeUtc(temp, original.LastWriteTimeUtc);
                if (!NativeMethods.SendToRecycleBin(input, Hwnd) || File.Exists(input)) { TryDelete(temp); return (false, -1); }
                string final = ClipCompressor.FinalOutput(input);
                if (File.Exists(final)) final = Path.Combine(Path.GetDirectoryName(input)!, Path.GetFileNameWithoutExtension(input) + " (compressé).mp4");
                File.Move(temp, final);
                return (true, size);
            }
            catch (Exception) { return (false, -1); }
        }
        return (false, -1);
    }

    private static void TryDelete(string f) { try { if (File.Exists(f)) File.Delete(f); } catch (Exception) { } }

    /// <summary>Lance ffmpeg en priorité basse et suit sa progression. Renvoie true s'il est allé jusqu'au bout.</summary>
    private Task<bool> RunFfmpeg(string ffmpeg, List<string> args, Action<double> progress, CancellationToken token) => Task.Run(async () =>
    {
        var psi = new ProcessStartInfo(ffmpeg) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi);
        if (p == null) return false;
        try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch (Exception) { }
        double duration = 0;
        bool ended = false;
        var errTask = Task.Run(async () =>
        {
            string? line;
            while ((line = await p.StandardError.ReadLineAsync()) != null)
                if (duration == 0 && ClipCompressor.ParseDuration(line) is double d) duration = d;
        });
        using var reg = token.Register(() => { try { p.Kill(true); } catch (Exception) { } });
        string? l;
        while ((l = await p.StandardOutput.ReadLineAsync()) != null)
        {
            if (ClipCompressor.ParseProgress(l) is double t && duration > 0)
            {
                double f = Math.Clamp(t / duration, 0, 1);
                Dispatcher.BeginInvoke(() => progress(f));
            }
            else if (l == "progress=end") ended = true;
        }
        await p.WaitForExitAsync();
        await errTask;
        return ended && p.ExitCode == 0 && !token.IsCancellationRequested;
    });

    /// <summary>Fenêtre de progression que l'utilisateur ne peut pas fermer ; <c>close</c> la ferme depuis le code.</summary>
    private (Window Win, TextBlock Status, ProgressBar Bar, Action Close) ProgressDialog(string title)
    {
        var win = NewDialog(title, 460);
        var root = new StackPanel { Margin = new Thickness(24, 22, 24, 22) };
        root.Children.Add(Header("\uE896", title, "Ne ferme pas l'app pendant l'opération."));
        var status = new TextBlock { Margin = new Thickness(0, 16, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        status.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        var bar = new ProgressBar { Minimum = 0, Maximum = 1, Height = 6, Margin = new Thickness(0, 8, 0, 0), IsIndeterminate = true };
        root.Children.Add(status);
        root.Children.Add(bar);
        win.Content = root;
        bool allow = false;
        win.Closing += (_, e) => { if (!allow) e.Cancel = true; };
        return (win, status, bar, () => { allow = true; win.Close(); });
    }
}
