using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using App_Photobooth.Modals;
using App_Photobooth.Utils;
using EOSDigital.API;
using EOSDigital.SDK;

namespace App_Photobooth.Forms
{
    public partial class Capture : Page
    {
        #region Variables and Constants
        private const int PHOTOS_PER_SESSION = 8;

        private int TIME_TO_START = 3;
        private int TIME_FIRST_PHOTO = 8; // sẽ reset từ AppState.Instance.FirstShotDelay trong ResetAllVariables

        private CanonAPI APIHandler;
        private Camera MainCamera;
        private List<Camera> CamList;
        private bool IsInit = false;
        private bool IsSessionOpen = false;
        private bool TakePhotoSuccess = false;

        private readonly ImageBrush bgbrush = new();
        private Action<BitmapImage> SetImageAction;

        private string sessionId = string.Empty;
        private static int fileSeq = 0;

        private DispatcherTimer _startTimer;
        private bool _startTicking;

        // LiveView → UI
        private int _evfProcessing = 0; // chống tái nhập
        private readonly TimeSpan _uiMinInterval = TimeSpan.FromMilliseconds(60); // ~16–30 fps
        private readonly Stopwatch _uiFpsWatch = Stopwatch.StartNew();
        private WriteableBitmap _wb;
        private readonly object _wbLock = new();

        // Trạng thái UI/phiên
        private volatile bool _uiDetached = false;    // Page rời màn hình
        private volatile bool _sessionEnding = false; // đã đủ ảnh / đang navigate

        // chặn vẽ rất ngắn lúc màn trập (tránh giật – không liên quan đen)
        private volatile bool _captureBusy = false;
        private DateTime _suppressPreviewUntil = DateTime.MinValue;

        // Đợi preview sáng trước khi đếm ảnh 1
        private volatile bool _hasPreview = false;     // đã nhận frame đủ sáng
        private const byte BrightnessThreshold = 12;   // 0..255: >=12 coi là không-đen
        private const int BrightnessSampleStep = 16;   // lấy mẫu mỗi 16px để tính nhanh

        // Đếm số lần chụp để refresh LiveView định kỳ
        private int _captureCount = 0;
        private DispatcherTimer _liveViewRefreshTimer;
        #endregion

        #region Logging
        private static void Log(string msg)
        {
            try { Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] [T{Thread.CurrentThread.ManagedThreadId}] {msg}"); } catch { }
        }
        private static void LogEx(string where, Exception ex)
        {
            Log($"{where} EX: {ex.GetType().Name}: {ex.Message}");
        }
        #endregion

        public Capture()
        {
            Log("Capture: ctor start");
            InitializeComponent();
            ResetAllVariables();
            APIHandler = new CanonAPI();
            ErrorHandler.SevereErrorHappened += ErrorHandler_SevereErrorHappened;
            ErrorHandler.NonSevereErrorHappened += ErrorHandler_NonSevereErrorHappened;
            SetImageAction = (BitmapImage img) => { bgbrush.ImageSource = img; };
            IsInit = true;
            Log("Capture: ctor done");
            StartLiveViewRefreshTimer();
            OpenSession();
        }

        public void Page_Unloaded(object sender, RoutedEventArgs e)
        {
            _uiDetached = true;
            _sessionEnding = true;

            Log("Capture: unload start");
            if (IsInit)
            {
                try
                {
                    if (_liveViewRefreshTimer != null)
                    {
                        _liveViewRefreshTimer.Stop();
                        _liveViewRefreshTimer.Tick -= null; // Detach event
                    }
                    if (MainCamera != null)
                    {
                        MainCamera.LiveViewUpdated -= MainCamera_LiveViewUpdated;
                        MainCamera.ProgressChanged  -= MainCamera_ProgressChanged;
                        MainCamera.StateChanged     -= MainCamera_StateChanged;
                        MainCamera.DownloadReady    -= MainCamera_DownloadReady;

                        if (MainCamera.IsLiveViewOn) MainCamera.StopLiveView();
                        CloseSession();
                    }
                }
                catch (Exception ex) { LogEx("Capture: unload", ex); }
                IsInit = false;
            }
            Log("Capture: unload done");
        }

        #region API Events
        private void MainCamera_LiveViewUpdated(Camera sender, Stream img)
        {
            // throttle ~30fps TRƯỚC khi set cờ
            if (_uiFpsWatch.Elapsed < _uiMinInterval) return;
            _uiFpsWatch.Restart();

            if (_uiDetached || _sessionEnding || !IsInit || !IsSessionOpen) return;
            if (_captureBusy && DateTime.UtcNow < _suppressPreviewUntil) return;
            if (Interlocked.Exchange(ref _evfProcessing, 1) == 1) return;

            try
            {
                using MemoryStream ms = new();
                img.CopyTo(ms);
                if (ms.Length < 16) return; // frame rỗng
                ms.Position = 0;

                BitmapDecoder decoder = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                BitmapFrame src = decoder.Frames[0];

                var fmt = new FormatConvertedBitmap(src, PixelFormats.Bgr32, null, 0);
                fmt.Freeze();

                int w = fmt.PixelWidth, h = fmt.PixelHeight;
                int stride = (w * fmt.Format.BitsPerPixel + 7) / 8;
                var pixels = new byte[stride * h];
                fmt.CopyPixels(pixels, stride, 0);

                // Tính độ sáng trung bình theo mẫu để biết khung đã “sáng” chưa
                bool frameIsBright = IsFrameBright(pixels, w, h, stride);
                if (frameIsBright) _hasPreview = true;

                // Thêm logging để debug
                Console.WriteLine($"LiveView frame: Bright={frameIsBright}, Suppressed={DateTime.UtcNow < _suppressPreviewUntil}, Busy={_captureBusy}");

                Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(() =>
                {
                    if (_uiDetached || _sessionEnding || !frameIsBright) return; // Chỉ update nếu frame sáng

                    lock (_wbLock)
                    {
                        try
                        {
                            if (_wb == null || _wb.PixelWidth != w || _wb.PixelHeight != h || _wb.Format != PixelFormats.Bgr32)
                            {
                                _wb = new WriteableBitmap(w, h, fmt.DpiX, fmt.DpiY, PixelFormats.Bgr32, null);
                            }

                            _wb.Lock();
                            try
                            {
                                _wb.WritePixels(new Int32Rect(0, 0, w, h), pixels, stride, 0);
                                _wb.AddDirtyRect(new Int32Rect(0, 0, w, h));
                            }
                            finally { _wb.Unlock(); }

                            if (!ReferenceEquals(LVCanvas.Background, bgbrush))
                                LVCanvas.Background = bgbrush;
                            bgbrush.ImageSource = _wb;
                        }
                        catch (Exception uiEx)
                        {
                            Console.WriteLine($"LiveView UI update skipped: {uiEx.Message}");
                        }
                    }
                }));
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error LiveViewUpdated: {ex}");
            }
            finally
            {
                Interlocked.Exchange(ref _evfProcessing, 0);
            }
        }

        private bool IsFrameBright(byte[] pixels, int width, int height, int stride)
        {
            long sum = 0, cnt = 0;
            int step = BrightnessSampleStep;
            for (int y = 0; y < height; y += step)
            {
                int row = y * stride;
                for (int x = 0; x < width; x += step)
                {
                    int idx = row + (x << 2); // BGRx
                    if (idx + 2 >= pixels.Length) continue;
                    byte b = pixels[idx + 0], g = pixels[idx + 1], r = pixels[idx + 2];
                    int y8 = (int)(0.2126 * r + 0.7152 * g + 0.0722 * b);
                    sum += y8; cnt++;
                }
            }
            if (cnt == 0) return false;
            byte avg = (byte)(sum / cnt);
            return avg >= BrightnessThreshold;
        }

        private void MainCamera_ProgressChanged(object sender, int progress)
        {
            try { Console.WriteLine($"Progress: {progress}%"); }
            catch (Exception ex) { ReportError(ex.Message, false); }
        }

        private void MainCamera_DownloadReady(Camera sender, DownloadInfo Info)
        {
            try
            {
                if (!ReferenceEquals(sender, MainCamera)) { Log("OnDownloadReady: skip (wrong camera)"); return; }

                string saveDir = @"C:\H2T\Originals";
                Directory.CreateDirectory(saveDir);

                string fileName = $"{sessionId}_{Interlocked.Increment(ref fileSeq):D3}.JPG";
                string savePath = System.IO.Path.Combine(saveDir, fileName);

                sender.DownloadFile(Info, saveDir, fileName);
                Console.WriteLine("Image Saved Done");

                AppState.Instance.SelectedPhotoPaths.Add(savePath);
            }
            catch (Exception ex)
            {
                ReportError(ex.Message, false);
            }
            finally
            {
                Application.Current.Dispatcher.BeginInvoke(new Action(async () =>
                {
                    SavingOverlay.Visibility = Visibility.Collapsed;
                    PhotoCountText.Text = $"{fileSeq} / {PHOTOS_PER_SESSION}";

                    if (fileSeq >= PHOTOS_PER_SESSION && TakePhotoSuccess)
                    {
                        _sessionEnding = true;

                        // ngắt EVF & event rồi mới navigate
                        try
                        {
                            if (MainCamera != null)
                            {
                                MainCamera.LiveViewUpdated -= MainCamera_LiveViewUpdated;
                                if (MainCamera.IsLiveViewOn) MainCamera.StopLiveView();
                            }
                        }
                        catch { }

                        LoadingProcessImage.Visibility = Visibility.Visible;
                        this.NavigationService?.Navigate(new Filter());
                    }
                    else
                    {
                        // Tăng thời gian chờ để LiveView ổn định
                        await Task.Delay(500); // Từ 200ms lên 500ms để tránh frame đen
                        if (!_sessionEnding && !_uiDetached)
                            CountDownTakePhoto();
                    }

                    _captureBusy = false;
                }), DispatcherPriority.Background);
            }
        }

        private void ErrorHandler_NonSevereErrorHappened(object sender, ErrorCode ex)
        {
            Console.WriteLine($"NonSevereErrorHappened: {ex}");
            ReportError($"SDK Error code: {ex} ({((int)ex).ToString("X")})", false);
        }

        private void ErrorHandler_SevereErrorHappened(object sender, Exception ex)
        {
            Console.WriteLine($"SevereErrorHappened: {ex}");
            ReportError(ex.Message, true);
        }

        private void MainCamera_StateChanged(Camera sender, StateEventID eventID, int parameter)
        {
            try
            {
                if (eventID == StateEventID.Shutdown && IsInit)
                {
                    Dispatcher.Invoke(delegate { CloseSession(); });
                }
            }
            catch (Exception ex) { ReportError(ex.Message, false); }
        }
        #endregion

        #region Error Modal (safe owner)
        private void ReportError(string message, bool lockdown, StateEventID eventID = StateEventID.CaptureError)
        {
            try
            {
                Console.WriteLine($"Report Error: {message}");

                var st = new StackTrace();
                var frame = st.GetFrame(1);
                var method = frame?.GetMethod();
                if (method != null)
                    Console.WriteLine($"Được gọi từ: {method.DeclaringType?.FullName}.{method.Name}");

                Application.Current.Dispatcher.BeginInvoke(new Action(() =>
                {
                    Window? owner =
                        Window.GetWindow(this) ??
                        Application.Current.MainWindow ??
                        (Application.Current.Windows.Count > 0 ? Application.Current.Windows[0] as Window : null);

                    string details = GetDetailsStateEventId(eventID);

                    if (owner != null)
                    {
                        ErrorModal.Show(
                            owner: owner,
                            title: "Lỗi kết nối máy ảnh",
                            message: "Đã xảy ra lỗi khi kết nối đến máy ảnh. Vui lòng kiểm tra kết nối.",
                            details: details,
                            primaryText: "Thử lại",
                            onPrimary: () => { fixCamera(); },
                            tertiaryText: "Thoát",
                            onTertiary: () => { Application.Current.Shutdown(); }
                        );
                    }
                    else
                    {
                        MessageBox.Show(
                            $"Đã xảy ra lỗi khi kết nối máy ảnh.\n\nChi tiết: {details}\n\n{message}",
                            "Lỗi kết nối máy ảnh",
                            MessageBoxButton.OK,
                            MessageBoxImage.Error
                        );
                    }
                }), DispatcherPriority.Normal);
            }
            catch
            {
                // nuốt để không làm rơi app trong đường báo lỗi
            }
        }

        private string GetDetailsStateEventId(StateEventID eventID)
        {
            string detailsError = "";
            Console.WriteLine($"GetDetailsStateEventId: {eventID}");
            switch (eventID)
            {
                case StateEventID.Shutdown:
                    detailsError = "Camera đã tắt";
                    break;
                case StateEventID.CaptureError:
                    detailsError = "Camera lỗi trong lúc chụp";
                    break;
                case StateEventID.InternalError:
                    detailsError = "Camera đang bận";
                    break;
                default:
                    detailsError = "Lỗi không xác định";
                    break;
            }
            return detailsError;
        }
        #endregion

        #region Session Helpers
        private void CloseSession()
        {
            if (MainCamera == null || !IsSessionOpen) return;
            try { MainCamera.CloseSession(); } catch { }
            IsSessionOpen = false;
        }

        private void OpenSession()
        {
            CamList = APIHandler.GetCameraList();
            if (CamList.Count > 0)
            {
                MainCamera = CamList[0];
                Console.WriteLine($"camera init ? {MainCamera.IsDisposed} - isLiveViewOn: {MainCamera.IsLiveViewOn}");
                if (!MainCamera.IsDisposed)
                {
                    MainCamera.OpenSession();
                    IsSessionOpen = true;
                    MainCamera.SetSetting(PropertyID.SaveTo, (int)SaveTo.Host);
                    MainCamera.SetCapacity(4096, int.MaxValue);

                    MainCamera.LiveViewUpdated += MainCamera_LiveViewUpdated;
                    MainCamera.ProgressChanged  += MainCamera_ProgressChanged;
                    MainCamera.StateChanged     += MainCamera_StateChanged;
                    MainCamera.DownloadReady    += MainCamera_DownloadReady;

                    // ✅ Start EVF một lần lúc mở phiên
                    if (!MainCamera.IsLiveViewOn)
                    {
                        try
                        {
                            MainCamera.StartLiveView();
                            LVCanvas.Background = bgbrush;
                            Console.WriteLine("✅ LiveView started");
                        }
                        catch (Exception)
                        {
                            ReportError("Không thể khởi động LiveView", false);
                        }
                    }

                    // 🔑 Chỉ bắt đầu đếm khi EVF đã có khung sáng
                    _ = KickoffAfterPreviewAsync();
                }
            }
            else
            {
                Application.Current.Dispatcher.BeginInvoke(new Action(() =>
                {
                    Window? owner =
                        Window.GetWindow(this) ??
                        Application.Current.MainWindow ??
                        (Application.Current.Windows.Count > 0 ? Application.Current.Windows[0] as Window : null);

                    ErrorModal.Show(
                        owner: owner ?? Application.Current.MainWindow!,
                        title: "Lỗi kết nối máy ảnh",
                        message: "Không thể kết nối đến máy ảnh. Vui lòng kiểm tra kết nối.",
                        details: null,
                        primaryText: "Thử lại",
                        onPrimary: () => { OpenSession(); }
                    );
                }));
            }
        }

        private async Task KickoffAfterPreviewAsync()
        {
            // đợi tối đa 2s để có frame sáng
            var ok = await WaitUntilPreviewAsync(2000);
            if (!ok) Console.WriteLine("⚠ EVF preview chưa sáng sau 2s – vẫn bắt đầu đếm để không treo UI.");
            if (!_sessionEnding && !_uiDetached) CountDownStartTime();
        }

        private void fixCamera()
        {
            if (MainCamera == null) return;
            try { if (MainCamera.IsLiveViewOn) MainCamera.StopLiveView(); } catch { }
            try { MainCamera.CloseSession(); } catch { }
            try { OpenSession(); } catch { }
        }

        private void StartLiveViewRefreshTimer()
        {
            _liveViewRefreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _liveViewRefreshTimer.Tick += (s, e) => {
                if (_captureCount % 5 == 0 && _captureCount > 0 && MainCamera.IsLiveViewOn)
                {
                    MainCamera.StopLiveView();
                    MainCamera.StartLiveView();
                    Console.WriteLine("✅ LiveView refreshed after 5 captures");
                }
            };
            _liveViewRefreshTimer.Start();
        }
        #endregion

        #region Shoot (KHÔNG stop EVF khi chụp)
        private async Task CommandTakePhotoAsync()
        {
            if (MainCamera == null || !IsSessionOpen) return;

            try
            {
                _captureBusy = true;
                _suppressPreviewUntil = DateTime.UtcNow.AddMilliseconds(300);
                _hasPreview = false; // Reset để đợi frame sáng sau khi chụp
                _captureCount++; // Đếm số lần chụp

                Console.WriteLine("[Shoot] Call TakePhoto()");
                MainCamera.TakePhoto();

                // Tạm dừng và restart LiveView để tránh frame đen sau chụp
                await Task.Delay(100);
                if (MainCamera.IsLiveViewOn)
                {
                    MainCamera.StopLiveView();
                    await Task.Delay(50);
                    MainCamera.StartLiveView();
                    Console.WriteLine("✅ LiveView restarted after capture");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("[Shoot] TakePhoto EX: " + ex);
                ReportError(ex.Message, false);
            }
            finally
            {
                await Task.Delay(50);
                _captureBusy = false;
            }
        }
        #endregion

        #region CONTROL UI
        public void CountDownStartTime()
        {
            if (_startTimer != null)
            {
                _startTimer.Stop();
                _startTimer.Tick -= StartTimer_Tick;
            }

            CountdownText2.Visibility = Visibility.Visible;
            CountdownText2.Text = $"Bắt đầu chụp sau: {TIME_TO_START}s";

            _startTimer = new DispatcherTimer(DispatcherPriority.Normal)
            {
                Interval = TimeSpan.FromSeconds(1)
            };
            _startTimer.Tick += StartTimer_Tick;
            _startTimer.Start();
        }

        private void StartTimer_Tick(object? sender, EventArgs e)
        {
            Console.WriteLine($"TakePhotoSuccess: {TakePhotoSuccess}");
            if (TakePhotoSuccess || _startTicking)
            {
                _startTimer.Tick -= StartTimer_Tick;
                _startTimer.Stop();
                return;
            }
            _startTicking = true;
            try
            {
                TIME_TO_START--;
                if (TIME_TO_START <= 0 && !TakePhotoSuccess)
                {
                    TakePhotoSuccess = true;
                    CountdownText2.Visibility = Visibility.Hidden;
                    CountDownTakePhoto();
                    return;
                }
                CountdownText2.Text = $"Bắt đầu chụp sau: {TIME_TO_START}s";
                Console.WriteLine($"Countdown start time: {TIME_TO_START}s");
            }
            finally
            {
                _startTicking = false;
            }
        }

        public void CountDownTakePhoto()
        {
            CountdownText.Text = $"{TIME_FIRST_PHOTO}";
            CountdownText.Visibility = Visibility.Visible;

            DispatcherTimer timer = new()
            {
                Interval = TimeSpan.FromSeconds(1)
            };
            timer.Tick += async (s, e) =>
            {
                TIME_FIRST_PHOTO--;
                CountdownText.Text = $"{TIME_FIRST_PHOTO}";
                Console.WriteLine($"Countdown take photo: {TIME_FIRST_PHOTO}s");
                if (TIME_FIRST_PHOTO < 0)
                {
                    timer.Stop();
                    TIME_FIRST_PHOTO = AppState.Instance.FirstShotDelay; // reset về cấu hình
                    CountdownText.Visibility = Visibility.Hidden;
                    SavingOverlay.Visibility = Visibility.Visible;

                    // Chụp (EVF vẫn chạy)
                    _ = CommandTakePhotoAsync();
                    TakePhotoSuccess = true;
                }
            };
            timer.Start();
        }
        #endregion

        #region Misc Helpers
        public void ResetAllVariables()
        {
            fileSeq = 0;
            sessionId = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            PhotoCountText.Text = $"{fileSeq} / {PHOTOS_PER_SESSION}";
            TakePhotoSuccess = false;
            TIME_TO_START = 3;
            TIME_FIRST_PHOTO = AppState.Instance.FirstShotDelay;
            _hasPreview = false;
        }

        private async Task<bool> WaitUntilPreviewAsync(int timeoutMs = 2000)
        {
            var start = DateTime.UtcNow;
            while ((DateTime.UtcNow - start).TotalMilliseconds < timeoutMs)
            {
                if (_hasPreview) return true;
                await Task.Delay(20);
            }
            return _hasPreview;
        }

        private void SaveVirtualPhoto()
        {
            try
            {
                if (bgbrush.ImageSource is not BitmapSource bitmap)
                {
                    Console.WriteLine("❌ SaveVirtualPhoto: No image to save");
                    return;
                }

                string saveDir = @"C:\H2T\Originals";
                Directory.CreateDirectory(saveDir);

                string fileName = $"{sessionId}_{fileSeq:D3}.JPG";
                string savePath = System.IO.Path.Combine(saveDir, fileName);

                BitmapEncoder encoder = new JpegBitmapEncoder { QualityLevel = 95 };
                encoder.Frames.Add(BitmapFrame.Create(bitmap));

                using (FileStream fs = new(savePath, System.IO.FileMode.Create, System.IO.FileAccess.Write))
                {
                    encoder.Save(fs);
                }

                AppState.Instance.SelectedPhotoPaths.Add(savePath);
                Console.WriteLine($"✅ Virtual photo saved: {savePath}");
            }
            catch (Exception ex)
            {
                Console.WriteLine("❌ SaveVirtualPhoto failed: " + ex.Message);
                ReportError("Không thể lưu ảnh chụp giả: " + ex.Message, false);
            }
        }
        #endregion
    }
}