using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using App_Photobooth.Utils;

namespace App_Photobooth.Forms
{
    public partial class Sticker : Page
    {
        private UIElement selectedSticker = null;
        private Point lastPosition;
        private double currentAngle = 0;

        private string layout = AppState.Instance.Layout;
        private string finalImage = AppState.Instance.finalImagePath;
        private int copies = AppState.Instance.TotalPhotos;
        private int scale = AppState.Instance.ScalePercent;
        private int offsetX = AppState.Instance.OffsetX;
        private int offsetY = AppState.Instance.OffsetY;
        private bool Landscape = AppState.Instance.Landscape;

        private DispatcherTimer countdownTimer;
        private int remainingSeconds = 60;

        // === RAM optimization ===
        private const int STICKER_THUMB_MAX = 96;   // thumbnail px cho danh sách
        private const int STICKER_BASE_MAX = 512;   // sticker decode khi đưa vào canvas
        private readonly Dictionary<string, BitmapImage> _thumbCache = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, BitmapImage> _stickerCache = new(StringComparer.OrdinalIgnoreCase);

        public Sticker()
        {
            InitializeComponent();

            // lấy lại state mới nhất
            copies = AppState.Instance.TotalPhotos;
            scale = AppState.Instance.ScalePercent;
            offsetX = AppState.Instance.OffsetX;
            offsetY = AppState.Instance.OffsetY;
            Landscape = AppState.Instance.Landscape;
            layout = AppState.Instance.Layout;
            finalImage = AppState.Instance.finalImagePath;

            StartCountdown();
            LoadBackgroundImage();
            LoadStickers();

            this.Unloaded += (_, __) => CleanupAndRelease();
        }

        // === Load background (final image) ===
        private void LoadBackgroundImage()
        {
            string path = AppState.Instance.finalImagePath;
            if (!File.Exists(path))
            {
                MessageBox.Show("Không tìm thấy ảnh: " + path);
                return;
            }

            try
            {
                // Đọc vào RAM 1 lần rồi thả file lock
                BitmapImage bmp = new();
                using (FileStream fs = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad; // load xong đóng stream
                    bmp.StreamSource = fs;
                    bmp.EndInit();
                }
                bmp.Freeze();

                BackgroundImage.Source = bmp;

                // Canvas khớp kích thước ảnh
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

        // === Optional: đổi background qua thumbnail khác (nếu có) ===
        private void Image_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (sender is Image img && img.Tag is string file)
            {
                BitmapImage bmp = LoadBitmap(file, STICKER_BASE_MAX);
                if (bmp == null) return;

                BackgroundImage.Source = bmp;
                BackgroundImage.Width = bmp.PixelWidth;
                BackgroundImage.Height = bmp.PixelHeight;
                FrameCanvas.Width = bmp.PixelWidth;
                FrameCanvas.Height = bmp.PixelHeight;
            }
        }

        // === Load sticker thumbnails (RAM-friendly) ===
        private void LoadStickers()
        {
            string stickerFolder = @"C:\H2T\Stickers";
            if (!Directory.Exists(stickerFolder)) return;

            foreach (string file in Directory.GetFiles(stickerFolder, "*.png"))
            {
                BitmapImage thumb = LoadBitmap(file, STICKER_THUMB_MAX, cache: _thumbCache);
                if (thumb == null) continue;

                Image img = new()
                {
                    Source = thumb,
                    Width = 80,
                    Height = 80,
                    Stretch = Stretch.Uniform,
                    Tag = file
                };
                img.MouseLeftButtonUp += Sticker_MouseLeftButtonUp;

                // viền trắng nhỏ cho dễ nhìn
                Border border = new()
                {
                    Width = 90,
                    Height = 90,
                    Background = Brushes.White,
                    Margin = new Thickness(5),
                    Child = img
                };

                StickerListPanel.Children.Add(border);
            }
        }

        // === Countdown ===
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
            PrintAndFinal(finalImage);
        }

        // === Add sticker to canvas (decode ~512px + Freeze + share) ===
        private void Sticker_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (sender is Image img && img.Tag is string file)
            {
                BitmapImage bmp = LoadBitmap(file, STICKER_BASE_MAX, cache: _stickerCache);
                if (bmp == null) return;

                Image sticker = new()
                {
                    Source = bmp,
                    Width = 300,
                    Height = 300,
                    RenderTransform = new TransformGroup
                    {
                        Children = new TransformCollection
                        {
                            new ScaleTransform(1.0, 1.0), // index 0
                            new RotateTransform(0),       // index 1
                            new TranslateTransform()      // index 2
                        }
                    },
                    RenderTransformOrigin = new Point(0.5, 0.5),
                    IsManipulationEnabled = true,
                    Cursor = Cursors.SizeAll,
                    Focusable = true
                };

                // Events
                sticker.MouseLeftButtonDown += Sticker_MouseLeftButtonDown;
                sticker.MouseMove += Sticker_MouseMove;
                sticker.MouseLeftButtonUp += Sticker_MouseLeftButtonUp_MoveRelease;
                sticker.MouseRightButtonDown += Sticker_MouseRightButtonDown;
                sticker.MouseWheel += Sticker_MouseWheel;
                sticker.ManipulationDelta += Sticker_ManipulationDelta;
                sticker.MouseDown += Sticker_MouseDown;

                FrameCanvas.Children.Add(sticker);
                Canvas.SetLeft(sticker, 200);
                Canvas.SetTop(sticker, 200);

                RenderOptions.SetBitmapScalingMode(sticker, BitmapScalingMode.LowQuality);
            }
        }

        private void Sticker_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is UIElement sticker)
            {
                selectedSticker = sticker;

                // bỏ hiệu ứng cũ
                foreach (Image child in FrameCanvas.Children.OfType<Image>())
                    child.Effect = null;

                // hiệu ứng chọn
                sticker.Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    Color = Colors.DeepSkyBlue,
                    BlurRadius = 20,
                    ShadowDepth = 0
                };

                lastPosition = e.GetPosition(FrameCanvas);
                sticker.CaptureMouse();
                e.Handled = true;
            }
        }

        private void Sticker_MouseMove(object sender, MouseEventArgs e)
        {
            if (selectedSticker != null && e.LeftButton == MouseButtonState.Pressed)
            {
                Point position = e.GetPosition(FrameCanvas);
                Vector delta = position - lastPosition;
                lastPosition = position;

                if (selectedSticker.RenderTransform is TransformGroup tg &&
                    tg.Children[2] is TranslateTransform tt)
                {
                    tt.X += delta.X;
                    tt.Y += delta.Y;
                }
            }
        }

        // ✅ Fix: RotateTransform ở index 1 (không phải 0)
        private void Sticker_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is Image sticker &&
                sticker.RenderTransform is TransformGroup tg &&
                tg.Children[1] is RotateTransform rt)
            {
                currentAngle = (rt.Angle + 15) % 360;
                rt.Angle = currentAngle;
            }
        }

        private async void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            countdownTimer?.Stop();

            // bỏ highlight
            foreach (Image child in FrameCanvas.Children.OfType<Image>())
                child.Effect = null;

            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render);

            int width = (int)Math.Round(FrameCanvas.ActualWidth);
            int height = (int)Math.Round(FrameCanvas.ActualHeight);
            if (width <= 0 || height <= 0)
            {
                width = (int)Math.Max(1, BackgroundImage.Width);
                height = (int)Math.Max(1, BackgroundImage.Height);
            }

            // Render -> Bgr24 (ít RAM hơn Pbgra32) -> JPEG
            RenderTargetBitmap rtb = new(width, height, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(FrameCanvas);

            FormatConvertedBitmap converted = new();
            converted.BeginInit();
            converted.Source = rtb;
            converted.DestinationFormat = PixelFormats.Bgr24;
            converted.EndInit();

            JpegBitmapEncoder encoder = new() { QualityLevel = 90 };
            encoder.Frames.Add(BitmapFrame.Create(converted));

            if (string.IsNullOrWhiteSpace(finalImage))
            {
                MessageBox.Show("Đường dẫn ảnh không hợp lệ!");
                return;
            }

            try
            {
                using (FileStream fs = new(finalImage, FileMode.Create))
                {
                    encoder.Save(fs);
                }

                PrintAndFinal(finalImage);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Lỗi khi lưu ảnh: " + ex.Message);
            }
        }

        private void PrintAndFinal(string finalImagePath)
        {
            ImagePrinter printer = new()
            {
                ScalePercent = scale,
                OffsetX = offsetX,
                OffsetY = offsetY,
                Landscape = Landscape
            };

            Console.WriteLine($"so luong ban sao: {copies}");
            if (layout == "2x6")
                printer.Print2x6(finalImagePath, (short)(copies / 2));
            else
                printer.Print4x6(finalImagePath, (short)copies);

            // dọn RAM trước khi rời trang
            CleanupAndRelease();

            this.NavigationService?.Navigate(new Final());
        }

        private void Sticker_MouseLeftButtonUp_MoveRelease(object sender, MouseButtonEventArgs e)
        {
            selectedSticker?.ReleaseMouseCapture();
        }

        private void Sticker_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (sender is Image sticker &&
                sticker.RenderTransform is TransformGroup tg &&
                tg.Children[0] is ScaleTransform st)
            {
                double step = 0.05;
                double newScale = st.ScaleX + (e.Delta > 0 ? step : -step);
                newScale = Math.Max(0.3, Math.Min(5.0, newScale));
                st.ScaleX = newScale;
                st.ScaleY = newScale;
            }
        }

        private void Sticker_ManipulationDelta(object sender, ManipulationDeltaEventArgs e)
        {
            if (sender is Image sticker &&
                sticker.RenderTransform is TransformGroup tg)
            {
                ScaleTransform? scale = tg.Children[0] as ScaleTransform;
                RotateTransform? rotate = tg.Children[1] as RotateTransform;
                TranslateTransform? translate = tg.Children[2] as TranslateTransform;

                scale.ScaleX *= e.DeltaManipulation.Scale.X;
                scale.ScaleY *= e.DeltaManipulation.Scale.Y;
                scale.ScaleX = Math.Max(0.3, Math.Min(3.0, scale.ScaleX));
                scale.ScaleY = Math.Max(0.3, Math.Min(3.0, scale.ScaleY));

                rotate.Angle += e.DeltaManipulation.Rotation;

                translate.X += e.DeltaManipulation.Translation.X;
                translate.Y += e.DeltaManipulation.Translation.Y;
            }

            e.Handled = true;
        }

        private void Sticker_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2 &&
                sender is Image sticker &&
                sticker.RenderTransform is TransformGroup tg &&
                tg.Children[1] is RotateTransform rt)
            {
                currentAngle = (rt.Angle + 15) % 360;
                rt.Angle = currentAngle;
            }
        }

        private void DeleteSticker_Click(object sender, RoutedEventArgs e)
        {
            if (selectedSticker != null && FrameCanvas.Children.Contains(selectedSticker))
            {
                if (selectedSticker is Image si) si.Source = null;
                FrameCanvas.Children.Remove(selectedSticker);
                selectedSticker = null;
            }
            else
            {
                MessageBox.Show("Không có sticker nào được chọn.");
            }
        }

        private void RotateLeft_Click(object sender, RoutedEventArgs e)
        {
            if (selectedSticker is Image sticker &&
                sticker.RenderTransform is TransformGroup tg &&
                tg.Children[1] is RotateTransform rt)
            {
                rt.Angle = (rt.Angle - 15 + 360) % 360;
            }
        }

        private void RotateRight_Click(object sender, RoutedEventArgs e)
        {
            if (selectedSticker is Image sticker &&
                sticker.RenderTransform is TransformGroup tg &&
                tg.Children[1] is RotateTransform rt)
            {
                rt.Angle = (rt.Angle + 15) % 360;
            }
        }

        private void ZoomIn_Click(object sender, RoutedEventArgs e) => ZoomSelectedSticker(1.1);
        private void ZoomOut_Click(object sender, RoutedEventArgs e) => ZoomSelectedSticker(0.9);

        private void ZoomSelectedSticker(double scaleFactor)
        {
            if (selectedSticker is Image sticker &&
                sticker.RenderTransform is TransformGroup tg &&
                tg.Children[0] is ScaleTransform st)
            {
                double newScale = st.ScaleX * scaleFactor;
                newScale = Math.Max(0.3, Math.Min(5.0, newScale));
                st.ScaleX = newScale;
                st.ScaleY = newScale;
            }
        }

        // === Helpers: decode ảnh với kích thước mục tiêu + cache ===
        private static BitmapImage LoadBitmap(string path, int targetMaxDim, Dictionary<string, BitmapImage> cache = null)
        {
            if (!File.Exists(path)) return null;

            if (cache != null && cache.TryGetValue(path, out BitmapImage? cached))
                return cached;

            try
            {
                BitmapImage bmp = new();
                using (FileStream fs = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad; // đọc xong bỏ lock
                    bmp.StreamSource = fs;
                    bmp.DecodePixelWidth = targetMaxDim; // giữ tỉ lệ, cạnh dài = targetMaxDim
                    bmp.EndInit();
                }
                bmp.Freeze();

                if (cache != null) cache[path] = bmp;
                return bmp;
            }
            catch
            {
                return null;
            }
        }

        // === Dọn tài nguyên & compact LOH tại ranh giới phiên ===
        private void CleanupAndRelease()
        {
            try { countdownTimer?.Stop(); } catch { }

            // clear sticker list
            try
            {
                foreach (Border border in StickerListPanel.Children.OfType<Border>())
                {
                    if (border.Child is Image im) im.Source = null;
                    border.Child = null;
                }
                StickerListPanel.Children.Clear();
            }
            catch { }

            // clear canvas images (sticker + background)
            try
            {
                foreach (Image img in FrameCanvas.Children.OfType<Image>())
                    img.Source = null;

                FrameCanvas.Children.Clear();
            }
            catch { }

            selectedSticker = null;

            // optional: clear caches (frozen images sẽ được GC thu hồi)
            _thumbCache.Clear();
            _stickerCache.Clear();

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
    }
}
