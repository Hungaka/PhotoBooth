using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using App_Photobooth.Database;
using App_Photobooth.Utils;
using QRCoder;

namespace App_Photobooth.Forms
{
    public partial class Final : Page
    {
        private string finalImagePath;
        private string finalVideoPath;

        // FFmpeg / IO
        private const string FFmpegPath = @"C:\ffmpeg-7.1.1-full_build\bin\ffmpeg.exe";
        private const string TempFramesDir = @"C:\H2T\FramesVideo";
        private const string OutputVideosDir = @"C:\H2T\Videos";
        private const int OUTPUT_FPS = 12;
        private const int OUTPUT_CRF = 30;
        private const string OUTPUT_PRESET = "ultrafast";

        // Lifetime
        private DispatcherTimer _autoTimer;
        private CancellationTokenSource _cts;
        private Process _ffmpegProc;

        public Final()
        {
            InitializeComponent();
            Loaded += Final_Loaded;
            Unloaded += Final_Unloaded;
        }

        private async void Final_Loaded(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel();
            _cts = new CancellationTokenSource();
            CancellationToken token = _cts.Token;

            try
            {
                // 1) Hiển thị QR (chỉ QR, không ảnh/video UI)
                LoadQr();

                finalImagePath = AppState.Instance.finalImagePath;

                // 2) Render video (nếu có frames), KHÔNG load vào UI
                string outVideo = await RenderFinalVideoAsync(token).ConfigureAwait(true);
                if (!string.IsNullOrEmpty(outVideo))
                {
                    finalVideoPath = outVideo;
                    AppState.Instance.finalVideoPath = outVideo;
                }
                else
                {
                    finalVideoPath = AppState.Instance.finalVideoPath; // fallback nếu đã có
                }

                // 3) Lưu DB & upload (ảnh + video, nếu tồn tại)
                await SaveDataAndPostCloudAsync(finalImagePath, finalVideoPath).ConfigureAwait(true);
            }
            catch (OperationCanceledException)
            {
                // bị hủy khi rời trang -> bỏ qua
            }
            finally
            {
                // 4) Tự quay về home
                StartAutoReturnTimer();
            }
        }

        private void Final_Unloaded(object sender, RoutedEventArgs e)
        {
            // Hủy mọi thứ khi rời trang để RAM về thấp nhất
            try { _cts?.Cancel(); } catch { }
            try
            {
                if (_ffmpegProc != null && !_ffmpegProc.HasExited)
                {
                    try { _ffmpegProc.Kill(entireProcessTree: true); } catch { }
                }
            }
            catch { }

            try { _autoTimer?.Stop(); } catch { }
            _autoTimer = null;

            // Thả QR image
            try { QrImage.Source = null; QrText.Text = string.Empty; } catch { }

            // Compact LOH tại ranh giới trang
            try
            {
                System.Runtime.GCSettings.LargeObjectHeapCompactionMode =
                    System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
            }
            catch { }
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }

        private void StartAutoReturnTimer()
        {
            _autoTimer?.Stop();
            _autoTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
            _autoTimer.Tick += (s, e) =>
            {
                _autoTimer.Stop();
                returnHome();
            };
            _autoTimer.Start();
        }

        // ============= RENDER VIDEO (không load vào UI) =============
        private async Task<string?> RenderFinalVideoAsync(CancellationToken token)
        {
            string sessionId = AppState.Instance.SessionId;
            Directory.CreateDirectory(OutputVideosDir);
            string output = Path.Combine(OutputVideosDir, $"{sessionId}.mp4");

            // Đã có video -> khỏi render
            if (File.Exists(output)) return output;

            // Kiểm tra có frame không (tiết kiệm IO/alloc)
            bool hasFrames = Directory.Exists(TempFramesDir) &&
                             Directory.EnumerateFiles(TempFramesDir, "frame_*.jpg").Any();
            if (!hasFrames)
            {
                Log("RenderVideo: no frames -> skip");
                return null;
            }

            string framePattern = Path.Combine(TempFramesDir, "frame_%04d.jpg");
            string vf = $"scale=trunc(iw/2)*2:trunc(ih/2)*2,fps={OUTPUT_FPS}";
            string args =
                $"-y -framerate {OUTPUT_FPS} -i \"{framePattern}\" " +
                $"-vf \"{vf}\" -c:v libx264 -preset {OUTPUT_PRESET} -crf {OUTPUT_CRF} " +
                "-pix_fmt yuv420p -movflags +faststart " +
                $"\"{output}\"";

            ProcessStartInfo psi = new()
            {
                FileName = FFmpegPath,
                Arguments = args,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = TempFramesDir
            };

            Log($"FFmpeg: {psi.FileName} {psi.Arguments}");

            using (Process proc = new()
            { StartInfo = psi, EnableRaisingEvents = true })
            {
                _ffmpegProc = proc;
                TaskCompletionSource<int> tcs = new();

                proc.OutputDataReceived += (s, e) => { if (!string.IsNullOrEmpty(e.Data)) Log("[FFmpeg-OUT] " + e.Data); };
                proc.ErrorDataReceived += (s, e) => { if (!string.IsNullOrEmpty(e.Data)) Log("[FFmpeg-ERR] " + e.Data); };
                proc.Exited += (s, e) => tcs.TrySetResult(proc.ExitCode);

                proc.Start();
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();

                using (token.Register(() =>
                {
                    try { if (!proc.HasExited) proc.Kill(entireProcessTree: true); } catch { }
                }))
                {
                    int exit = await tcs.Task.ConfigureAwait(false);
                    Log($"FFmpeg: exit {exit}");
                }
            }
            _ffmpegProc = null;

            // Dọn frames tạm để giải phóng đĩa và tránh quét lại
            try
            {
                if (Directory.Exists(TempFramesDir))
                {
                    Directory.Delete(TempFramesDir, recursive: true);
                    Log("Recording: temp frames cleared");
                }
            }
            catch (Exception ex) { LogEx("Recording: clear temp", ex); }

            return File.Exists(output) ? output : null;
        }

        // ============= LƯU DB + UPLOAD SAU KHI RENDER =============
        private async Task SaveDataAndPostCloudAsync(string finalImage, string finalVideo)
        {
            string sessionId = AppState.Instance.SessionId;

            if (!string.IsNullOrWhiteSpace(finalImage))
                SqliteHelper.AddNewFileItem(finalImage, "image", sessionId);

            if (!string.IsNullOrWhiteSpace(finalVideo))
                SqliteHelper.AddNewFileItem(finalVideo, "video", sessionId);

            // Upload ảnh (nếu có)
            if (!string.IsNullOrWhiteSpace(finalImage) && File.Exists(finalImage))
            {
                bool ok = await App.PhotoCloudInstance.UploadImageToCloudAsync(finalImage, sessionId).ConfigureAwait(true);
                if (ok) SqliteHelper.UpdateFileItemUploadStatus(finalImage, true);
            }

            // Upload video (nếu có)
            if (!string.IsNullOrWhiteSpace(finalVideo) && File.Exists(finalVideo))
            {
                bool ok = await App.PhotoCloudInstance.UploadVideoToCloudAsync(finalVideo, sessionId).ConfigureAwait(true);
                if (ok) SqliteHelper.UpdateFileItemUploadStatus(finalVideo, true);
            }

            SqliteHelper.AddNewTransaction(sessionId, AppState.Instance.TotalAmount, AppState.Instance.TotalPhotos);
        }

        // ============= QR ONLY =============
        private void LoadQr()
        {
            string machineCode = AppState.Instance.MachineId;
            string sessionID = AppState.Instance.SessionId;
            string qrText = $"http://103.124.92.155:5043/view?machineCode={machineCode}&sessionID={sessionID}";
            if (string.IsNullOrWhiteSpace(qrText)) return;

            QrText.Text = qrText;
            QrImage.Source = GenerateQrPngImageSource(qrText, pixelsPerModule: 18, drawQuietZones: true);
        }

        private static ImageSource GenerateQrPngImageSource(string content, int pixelsPerModule = 18, bool drawQuietZones = true)
        {
            using QRCodeGenerator generator = new();
            using QRCodeData data = generator.CreateQrCode(content, QRCodeGenerator.ECCLevel.M);
            PngByteQRCode pngQr = new(data);

            // Xuất thẳng PNG bytes, không giữ đối tượng đồ họa trung gian
            byte[] pngBytes = pngQr.GetGraphic(pixelsPerModule, drawQuietZones: drawQuietZones);
            return LoadBitmapImage(pngBytes);
        }

        private static BitmapImage LoadBitmapImage(byte[] bytes)
        {
            BitmapImage bi = new();
            using (MemoryStream ms = new(bytes, writable: false))
            {
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad; // load xong đóng stream
                bi.StreamSource = ms;
                bi.EndInit();
            }
            bi.Freeze(); // share an toàn
            return bi;
        }

        // ============= UTIL =============
        private static void Log(string msg)
        {
            try { Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] [T{System.Threading.Thread.CurrentThread.ManagedThreadId}] {msg}"); } catch { }
        }
        private static void LogEx(string where, Exception ex) => Log($"{where} EX: {ex.GetType().Name}: {ex.Message}");

        private void returnHome()
        {
            AppState.Instance.Reset(compactLoh: true, trimWorkingSet: true, dropEventSubscribers: false);
            try
            {
                System.Runtime.GCSettings.LargeObjectHeapCompactionMode =
                    System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
            }
            catch { }
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            if (Application.Current.MainWindow is MainWindow mainWindow)
                mainWindow.MainFrame.Navigate(new Layouts());
        }
    }
}
