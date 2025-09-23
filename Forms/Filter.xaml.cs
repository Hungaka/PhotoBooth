// Filter.xaml.cs  — bản dùng FFmpeg cho PREVIEW + tối ưu RAM
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using App_Photobooth.Utils;

namespace App_Photobooth.Forms
{
    public partial class Filter : Page
    {
        // ==== Config ====
        private const string FFmpegPath = @"C:\ffmpeg-7.1.1-full_build\bin\ffmpeg.exe";
        private const int PREVIEW_MAX_DIM = 1600;   // tối đa 1200–1800 tuỳ màn hình preview của bạn
        private const int SESSION_SECONDS = 60;     // thời gian chọn filter

        // ==== State ====
        private BitmapImage originalImageThumb;     // ảnh gốc DOWN-SCALED (hiển thị ban đầu)
        private List<string> PhotoPaths;
        private string currentFilter = "Gốc";

        private DispatcherTimer countdownTimer;
        private int remainingSeconds = SESSION_SECONDS;

        private CancellationTokenSource _previewCts;

        public Filter()
        {
            InitializeComponent();
            PhotoPaths = AppState.Instance.SelectedPhotoPaths;

            LoadBackgroundImage();   // hiển thị ảnh đầu tiên (downscaled)
            LoadFilters();
            StartCountdown();
        }

        #region Countdown
        private void StartCountdown()
        {
            CountdownText.Text = $"Thời gian còn lại: {remainingSeconds}s";

            countdownTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(1)
            };
            countdownTimer.Tick += (s, e) =>
            {
                remainingSeconds--;
                CountdownText.Text = $"Thời gian còn lại: {remainingSeconds}s";
                if (remainingSeconds <= 0)
                {
                    countdownTimer.Stop();
                    HandleSessionTimeout();
                }
            };
            countdownTimer.Start();
        }

        private void HandleSessionTimeout()
        {
            ApplyFilterFinal();
        }
        #endregion

        #region Initial image (downscaled, no filter)
        private void LoadBackgroundImage()
        {
            string path = PhotoPaths[0];
            if (!File.Exists(path))
            {
                MessageBox.Show("Không tìm thấy ảnh: " + path);
                return;
            }

            try
            {
                // Downscale bằng FFmpeg để đồng nhất tone/scale pipeline preview
                BitmapImage? bmp = FfmpegPreviewRenderer.RenderSync(
                    FFmpegPath, path, /*vf*/ null, PREVIEW_MAX_DIM);

                if (bmp == null)
                {
                    // Nếu FFmpeg lỗi, fallback decode WPF
                    bmp = DecodeDownScaledFallback(path, PREVIEW_MAX_DIM);
                }

                originalImageThumb = bmp;

                BackgroundImage.Source = bmp;
                BackgroundImage.Width = bmp.PixelWidth;
                BackgroundImage.Height = bmp.PixelHeight;

                FrameCanvas.Width = bmp.PixelWidth;
                FrameCanvas.Height = bmp.PixelHeight;

                if (!FrameCanvas.Children.Contains(BackgroundImage))
                    FrameCanvas.Children.Add(BackgroundImage);

                RenderOptions.SetBitmapScalingMode(BackgroundImage, BitmapScalingMode.LowQuality);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Lỗi load ảnh: " + ex.Message);
            }
        }

        private static BitmapImage DecodeDownScaledFallback(string path, int maxDim)
        {
            BitmapImage bmp = new();
            bmp.BeginInit();
            bmp.UriSource = new Uri(path, UriKind.Absolute);
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = maxDim; // tạm, WPF auto giữ tỉ lệ
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        #endregion

        #region Filter buttons
        private void LoadFilters()
        {
            //string[] filters = new[] { "Gốc", "Trắng đen", "Tăng sáng", "Mịn da", "Vintage", "Retro", "Booth B/W", "Studio Pastel" };
            string[] filters = new[] { "Gốc", "Trắng đen", "Tăng sáng", "Mịn da", "Vintage", "Retro" };

            foreach (string name in filters)
            {
                Button btn = new()
                {
                    Content = name,
                    Tag = name,
                    Style = (Style)FindResource("FilterChipStyle")
                };

                btn.Click += FilterButton_Click;
                FilterListPanel.Children.Add(btn);
            }
        }

        private async void FilterButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button btn || btn.Tag is not string filterName) return;
            await PreviewFilterAsync(filterName);
        }
        #endregion

        #region Preview via FFmpeg (downscale + filter)
        private async Task PreviewFilterAsync(string filterName)
        {
            _previewCts?.Cancel();
            CancellationTokenSource cts = new();
            _previewCts = cts;
            CancellationToken token = cts.Token;

            currentFilter = filterName;

            try
            {
                ShowLoading(true);
                FilterListPanel.IsEnabled = false;

                // debounce nhỏ nếu user bấm liên tiếp
                await Task.Delay(120, token);

                string input = PhotoPaths[0];
                string? vf = GetFfmpegFilterGraph(filterName);

                BitmapImage? preview = await FfmpegPreviewRenderer.RenderAsync(
                    FFmpegPath, input, vf, PREVIEW_MAX_DIM, token);

                if (token.IsCancellationRequested || preview == null) return;

                // Nhả source cũ trước khi gán mới để giảm giữ RAM
                if (BackgroundImage.Source is BitmapImage old)
                {
                    BackgroundImage.Source = null;
                    old.StreamSource?.Dispose();
                }

                BackgroundImage.Source = preview;
                BackgroundImage.Width = preview.PixelWidth;
                BackgroundImage.Height = preview.PixelHeight;

                FrameCanvas.Width = preview.PixelWidth;
                FrameCanvas.Height = preview.PixelHeight;
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                MessageBox.Show("Lỗi FFmpeg preview: " + ex.Message);
            }
            finally
            {
                if (ReferenceEquals(_previewCts, cts))
                {
                    FilterListPanel.IsEnabled = true;
                    ShowLoading(false);
                }
            }
        }
        #endregion

        #region Apply final (full-res, in-place)
        private async void ApplyButton_Click(object sender, EventArgs e)
        {
            countdownTimer?.Stop();
            ApplyFilterFinal();
        }

        private async void ApplyFilterFinal()
        {
            ShowLoading(true);
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render);

            try
            {
                if (currentFilter != "Gốc")
                {
                    foreach (string path in PhotoPaths)
                    {
                        if (!File.Exists(path)) continue;
                        bool ok = await ApplyFilterToFileAsync(path, currentFilter);
                        if (!ok) Console.WriteLine("FFmpeg failed on: " + path);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Lỗi khi áp dụng filter: " + ex.Message);
            }
            finally
            {
                await Task.Delay(200);
                // Dọn UI/state
                _previewCts?.Cancel(); _previewCts = null;
                FilterListPanel.IsEnabled = true;

                BackgroundImage.Source = null;
                FrameCanvas.Children.Clear();
                originalImageThumb = null;

                // Compact LOH ở ranh giới phiên để thu hồi các mảng lớn
                try
                {
                    System.Runtime.GCSettings.LargeObjectHeapCompactionMode =
                        System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
                }
                catch { }
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();

                ShowLoading(false);

                // Chuyển trang
                this.NavigationService?.Navigate(new ChooseImages());
            }
        }

        private async Task<bool> ApplyFilterToFileAsync(string inputPath, string filterName)
        {
            if (string.IsNullOrWhiteSpace(inputPath) || !File.Exists(inputPath))
                return false;

            string? vf = GetFfmpegFilterGraph(filterName);
            if (string.IsNullOrEmpty(vf)) return true;

            if (!File.Exists(FFmpegPath))
            {
                MessageBox.Show("Không tìm thấy FFmpeg tại: " + FFmpegPath);
                return false;
            }

            string dir = Path.GetDirectoryName(inputPath)!;
            string nameNoExt = Path.GetFileNameWithoutExtension(inputPath);
            string ext = Path.GetExtension(inputPath).ToLowerInvariant();
            string tmpOut = Path.Combine(dir, nameNoExt + "_fftmp" + ext);

            string encArgs = ext switch
            {
                ".png" => "-c:v png -compression_level 9",
                _ => "-c:v mjpeg -q:v 2" // JPEG chất lượng cao
            };

            string args = $"-y -hide_banner -loglevel error -i \"{inputPath}\" -vf \"{vf}\" -frames:v 1 {encArgs} \"{tmpOut}\"";

            ProcessStartInfo psi = new()
            {
                FileName = FFmpegPath,
                Arguments = args,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using Process p = new() { StartInfo = psi };
            try
            {
                p.Start();
                await p.WaitForExitAsync();

                if (p.ExitCode == 0 && File.Exists(tmpOut))
                {
                    File.Copy(tmpOut, inputPath, overwrite: true);
                    TryDelete(tmpOut);
                    return true;
                }
                else
                {
                    TryDelete(tmpOut);
                    return false;
                }
            }
            catch
            {
                TryDelete(tmpOut);
                return false;
            }
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }
        #endregion

        #region FFmpeg filter graphs (giữ nguyên/đồng bộ với final)
        private static string? GetFfmpegFilterGraph(string filterName)
        {
            switch (filterName)
            {
                case "Gốc":
                    return null;

                case "Trắng đen":
                    return "format=gray";

                case "Tăng sáng":
                    return "eq=brightness=0.08:contrast=1.05";

                case "Mịn da":
                    // nếu build không có bilateral, có thể thử: smartblur=ls=1.0:-1.0:0.5
                    return "format=yuv444p,bilateral=sigmaS=3:sigmaR=2,eq=saturation=1.05";

                case "Vintage":
                    return "colorchannelmixer=.393:.769:.189:0:.349:.686:.168:0:.272:.534:.131,eq=contrast=0.95,vignette,noise=alls=4:allf=t";

                case "Retro":
                    return "colorbalance=rs=0.10:gs=0.05:bs=-0.05:rh=0.08:bh=-0.05,eq=saturation=0.90,vignette,noise=alls=6:allf=t";

                case "Booth B/W":
                    return "format=gray,eq=brightness=0.02:contrast=1.10,vignette,noise=alls=8:allf=t";

                case "Studio Pastel":
                    return "eq=saturation=0.88:contrast=0.98:brightness=0.02,colorbalance=rs=0.06:bs=-0.06,vignette,noise=alls=4:allf=t";

                default:
                    return null;
            }
        }
        #endregion

        #region UI helpers
        private void ShowLoading(bool show)
        {
            LoadingOverlay.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        }
        #endregion
    }

    // ======================= FFmpeg Preview Renderer =======================
    internal static class FfmpegPreviewRenderer
    {
        /// <summary>
        /// Render preview async bằng FFmpeg (downscale + filter) -> BitmapImage (đã Freeze).
        /// </summary>
        public static async Task<BitmapImage?> RenderAsync(
            string ffmpegPath, string inputPath, string? ffmpegFilterGraph,
            int targetMaxDim, CancellationToken ct)
        {
            if (!File.Exists(ffmpegPath) || !File.Exists(inputPath))
                return null;

            string tmpOut = Path.Combine(
                Path.GetTempPath(),
                $"pb_preview_{Path.GetFileNameWithoutExtension(inputPath)}_{Guid.NewGuid():N}.jpg");

            string scale = $"scale='min({targetMaxDim},iw)':-2";
            string vf = string.IsNullOrEmpty(ffmpegFilterGraph) ? scale : $"{scale},{ffmpegFilterGraph}";

            string args = $"-y -hide_banner -loglevel error -threads 2 -i \"{inputPath}\" " +
                          $"-vf \"{vf}\" -frames:v 1 -q:v 3 \"{tmpOut}\"";

            ProcessStartInfo psi = new()
            {
                FileName = ffmpegPath,
                Arguments = args,
                UseShellExecute = false,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                CreateNoWindow = true
            };

            using Process p = new() { StartInfo = psi };
            p.Start();

            using (ct.Register(() => TryKillTree(p)))
            {
                await p.WaitForExitAsync();
            }

            if (ct.IsCancellationRequested) { TryDelete(tmpOut); return null; }
            if (p.ExitCode != 0 || !File.Exists(tmpOut)) { TryDelete(tmpOut); return null; }

            try
            {
                BitmapImage bmp = new();
                using (FileStream fs = File.OpenRead(tmpOut))
                {
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.StreamSource = fs;
                    bmp.EndInit();
                    bmp.Freeze();
                }
                return bmp;
            }
            finally
            {
                TryDelete(tmpOut);
            }
        }

        /// <summary>
        /// Bản sync (dùng lúc load ảnh ban đầu) — vẫn an toàn vì chỉ gọi 1 lần.
        /// </summary>
        public static BitmapImage? RenderSync(string ffmpegPath, string inputPath, string? ffmpegFilterGraph, int targetMaxDim)
        {
            if (!File.Exists(ffmpegPath) || !File.Exists(inputPath))
                return null;

            string tmpOut = Path.Combine(
                Path.GetTempPath(),
                $"pb_preview_{Path.GetFileNameWithoutExtension(inputPath)}_{Guid.NewGuid():N}.jpg");

            string scale = $"scale='min({targetMaxDim},iw)':-2";
            string vf = string.IsNullOrEmpty(ffmpegFilterGraph) ? scale : $"{scale},{ffmpegFilterGraph}";

            string args = $"-y -hide_banner -loglevel error -threads 2 -i \"{inputPath}\" " +
                          $"-vf \"{vf}\" -frames:v 1 -q:v 3 \"{tmpOut}\"";

            ProcessStartInfo psi = new()
            {
                FileName = ffmpegPath,
                Arguments = args,
                UseShellExecute = false,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                CreateNoWindow = true
            };

            using Process p = new() { StartInfo = psi };
            try
            {
                p.Start();
                p.WaitForExit();

                if (p.ExitCode != 0 || !File.Exists(tmpOut)) { TryDelete(tmpOut); return null; }

                BitmapImage bmp = new();
                using (FileStream fs = File.OpenRead(tmpOut))
                {
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.StreamSource = fs;
                    bmp.EndInit();
                    bmp.Freeze();
                }
                return bmp;
            }
            catch
            {
                return null;
            }
            finally
            {
                TryDelete(tmpOut);
            }
        }

        private static void TryKillTree(Process p)
        {
            try { if (!p.HasExited) p.Kill(entireProcessTree: true); } catch { }
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }
    }
}
