using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Xml.Linq;
using App_Photobooth.Utils;
using QRCoder;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfImage = System.Windows.Controls.Image;

namespace App_Photobooth.Forms
{
    public partial class ChooseImages : Page
    {
        private string frameDir;
        private Dictionary<int, WpfImage> photoSlots = new();
        private Dictionary<int, bool> slotUsed = new();
        private double? qrLeft, qrTop, qrWidth, qrHeight;
        private string printerName = ""; // optional
        private List<string> PhotoPaths;
        private string SessionId = AppState.Instance.SessionId;
        private string MachineId = AppState.Instance.MachineId;
        private readonly List<int> _assignHistory = new();

        private DispatcherTimer countdownTimer;
        private int remainingSeconds = 60;

        // ===== RAM optimization constants =====
        private const int THUMB_MAX_DIM = 240;          // thumbnail decode max side
        private const double SLOT_SCALE_MARGIN = 1.25;  // decode ~25% bigger than slot

        public ChooseImages()
        {
            InitializeComponent();
            StartCountdown();
            UseLayoutRounding = true;

            frameDir = AppState.Instance.SelectedFramePath;
            LoadFrameAndTemplate();
            LoadImageList();

            // đảm bảo dọn tài nguyên khi rời trang
            this.Unloaded += (_, __) => CleanupAndRelease();
        }

        #region Countdown
        private void StartCountdown()
        {
            CountdownText.Text = $"Thời gian còn lại: {remainingSeconds}s";

            countdownTimer = new DispatcherTimer();
            countdownTimer.Interval = TimeSpan.FromSeconds(1);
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
            SaveFinalImage();
        }
        #endregion

        #region Frame & template
        private void LoadFrameAndTemplate()
        {
            string backgroundPath = Directory
                .EnumerateFiles(frameDir, "*.png")
                .FirstOrDefault(f => !Path.GetFileName(f).ToLower().Contains("preview"));

            string templatePath = System.IO.Path.Combine(frameDir, "template.xml");
            if (!File.Exists(templatePath)) return;

            XDocument doc = XDocument.Load(templatePath);
            XElement root = doc.Root;

            double templateWidth = double.Parse(root.Attribute("Width")?.Value ?? "1200");
            double templateHeight = double.Parse(root.Attribute("Height")?.Value ?? "1800");

            AppState.Instance.Landscape = templateWidth > templateHeight;

            BackgroundImage.Width = templateWidth;
            BackgroundImage.Height = templateHeight;
            FrameCanvas.Width = templateWidth;
            FrameCanvas.Height = templateHeight;

            FrameCanvas.Children.Clear();

            // Tạo các slot ảnh
            IEnumerable<XElement> photos = root.Element("Elements").Elements("Photo");
            foreach (XElement photo in photos)
            {
                double left = double.Parse(photo.Attribute("Left").Value);
                double top = double.Parse(photo.Attribute("Top").Value);
                double width = double.Parse(photo.Attribute("Width").Value);
                double height = double.Parse(photo.Attribute("Height").Value);
                int number = int.Parse(photo.Attribute("PhotoNumber").Value);

                WpfImage img = new()
                {
                    Width = width,
                    Height = height,
                    Stretch = Stretch.UniformToFill,
                    Tag = number
                };
                img.MouseLeftButtonUp += FrameImage_MouseLeftButtonUp;

                Border border = new()
                {
                    Width = width,
                    Height = height,
                    BorderBrush = WpfBrushes.Transparent,
                    BorderThickness = new Thickness(1),
                    Child = img
                };

                Canvas.SetLeft(border, left);
                Canvas.SetTop(border, top);
                FrameCanvas.Children.Add(border);

                photoSlots[number] = img;
                slotUsed[number] = false;
            }

            // Thêm frame nền (thường là PNG có alpha) lên trên cùng
            if (File.Exists(backgroundPath))
            {
                // decode đúng kích thước template để tiết kiệm RAM
                BitmapImage bg = new();
                using (FileStream fs = new(backgroundPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    bg.BeginInit();
                    bg.CacheOption = BitmapCacheOption.OnLoad;
                    bg.StreamSource = fs;
                    bg.DecodePixelWidth = (int)templateWidth;
                    bg.DecodePixelHeight = (int)templateHeight;
                    bg.EndInit();
                }
                bg.Freeze();
                BackgroundImage.Source = bg;
            }
            FrameCanvas.Children.Add(BackgroundImage);

            XElement qrCodeElement = root.Element("Elements").Element("QrCode");
            if (qrCodeElement != null)
            {
                qrLeft = double.Parse(qrCodeElement.Attribute("Left")?.Value ?? "0");
                qrTop = double.Parse(qrCodeElement.Attribute("Top")?.Value ?? "0");
                qrWidth = double.Parse(qrCodeElement.Attribute("Width")?.Value ?? "300");
                qrHeight = double.Parse(qrCodeElement.Attribute("Height")?.Value ?? "300");
            }
        }
        #endregion

        #region Image list (thumbnails)
        private void LoadImageList()
        {
            PhotoPaths = AppState.Instance.SelectedPhotoPaths;
            if (PhotoPaths == null || PhotoPaths.Count == 0) return;

            foreach (string file in PhotoPaths)
            {
                if (!File.Exists(file)) continue;

                // decode nhỏ cho thumbnail
                BitmapImage thumb = null;
                try { thumb = LoadThumb(file, THUMB_MAX_DIM); }
                catch { continue; }

                WpfImage img = new()
                {
                    Source = thumb,
                    Width = 200,
                    Height = 140,
                    Margin = new Thickness(8),
                    Stretch = Stretch.Uniform,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Tag = file // lưu path gốc để gán slot từ file gốc (decode theo slot)
                };

                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                img.MouseLeftButtonUp += Image_MouseLeftButtonUp;
                ImageListPanel.Children.Add(img);
            }
        }
        #endregion

        #region Assign image to slot
        private void Image_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (sender is WpfImage thumb && thumb.Tag is string filePath)
            {
                int nextSlot = slotUsed.FirstOrDefault(kvp => !kvp.Value).Key;
                if (nextSlot != 0 && photoSlots.ContainsKey(nextSlot))
                {
                    FillSlotFromPath(nextSlot, filePath); // decode theo slot
                    slotUsed[nextSlot] = true;
                    _assignHistory.Add(nextSlot);
                }
            }
        }

        private void FrameImage_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (sender is WpfImage img && img.Tag is int number)
            {
                img.Source = null;
                if (slotUsed.ContainsKey(number))
                    slotUsed[number] = false;

                for (int i = _assignHistory.Count - 1; i >= 0; i--)
                {
                    if (_assignHistory[i] == number)
                    {
                        _assignHistory.RemoveAt(i);
                        break;
                    }
                }
            }
        }

        // Đưa một file ảnh vào đúng slot (decode gần kích thước slot -> crop -> resize)
        private void FillSlotFromPath(int slotNumber, string filePath)
        {
            if (!photoSlots.TryGetValue(slotNumber, out WpfImage? frameImage)) return;
            if (!File.Exists(filePath)) return;

            try
            {
                int targetWidth = (int)Math.Max(1, frameImage.Width);
                int targetHeight = (int)Math.Max(1, frameImage.Height);

                // decode gần kích thước slot để RAM nhỏ + sắc nét
                BitmapImage bmp = LoadScaledForSlot(filePath, targetWidth, targetHeight);

                // crop theo tỉ lệ khung
                BitmapSource cropped = CropToAspectRatio(bmp, targetWidth, targetHeight);

                // resize chính xác vào slot
                TransformedBitmap resized = new();
                resized.BeginInit();
                resized.Source = cropped;
                resized.Transform = new ScaleTransform(
                    (double)targetWidth / cropped.PixelWidth,
                    (double)targetHeight / cropped.PixelHeight
                );
                resized.EndInit();

                frameImage.Source = resized;
            }
            catch
            {
                // ignore file lỗi
            }
        }
        #endregion

        #region Render final & navigation
        private async void SaveFinalImage()
        {
            AutoFillEmptySlots();
            await Task.Delay(600); // đảm bảo UI render xong

            WpfImage qrImg = null;

            // chèn QR nếu có config
            if (qrLeft.HasValue && qrTop.HasValue && qrWidth.HasValue && qrHeight.HasValue)
            {
                string machineCode = AppState.Instance.MachineId;
                string sessionID = AppState.Instance.SessionId;
                string qrText = $"http://103.124.92.155:5043/view?machineCode={machineCode}&sessionID={sessionID}";

                using QRCodeGenerator qrGenerator = new();
                QRCodeData qrData = qrGenerator.CreateQrCode(qrText, QRCodeGenerator.ECCLevel.Q);
                PngByteQRCode qrCode = new(qrData);
                byte[] qrBytes = qrCode.GetGraphic(20);

                BitmapImage qrImage = new();
                using (MemoryStream ms = new(qrBytes))
                {
                    qrImage.BeginInit();
                    qrImage.CacheOption = BitmapCacheOption.OnLoad;
                    qrImage.StreamSource = ms;
                    qrImage.EndInit();
                }
                qrImage.Freeze();

                qrImg = new WpfImage
                {
                    Width = qrWidth.Value,
                    Height = qrHeight.Value,
                    Source = qrImage,
                    Stretch = Stretch.Uniform
                };

                Canvas.SetLeft(qrImg, qrLeft.Value);
                Canvas.SetTop(qrImg, qrTop.Value);
                FrameCanvas.Children.Add(qrImg);
            }

            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render);

            int width = (int)Math.Round(FrameCanvas.ActualWidth);
            int height = (int)Math.Round(FrameCanvas.ActualHeight);
            if (width <= 0 || height <= 0)
            {
                // fallback theo BackgroundImage
                width = (int)Math.Max(1, BackgroundImage.Width);
                height = (int)Math.Max(1, BackgroundImage.Height);
            }

            // Render canvas
            RenderTargetBitmap rtb = new(width, height, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(FrameCanvas);

            // BGR24 for JPEG
            FormatConvertedBitmap converted = new();
            converted.BeginInit();
            converted.Source = rtb;
            converted.DestinationFormat = PixelFormats.Bgr24;
            converted.EndInit();

            JpegBitmapEncoder encoder = new() { QualityLevel = 90 };
            encoder.Frames.Add(BitmapFrame.Create(converted));

            string folder = @"C:\H2T\Prints";
            if (!Directory.Exists(folder)) Directory.CreateDirectory(folder);

            string filename = $"photo_{DateTime.Now:yyyyMMdd_HHmmss}.jpg";
            string path = System.IO.Path.Combine(folder, filename);

            using (FileStream fs = new(path, FileMode.Create))
            {
                encoder.Save(fs);
            }

            if (qrImg != null)
                FrameCanvas.Children.Remove(qrImg);

            AppState.Instance.SetFinalImagePath(path);

            // dọn RAM trước khi rời trang
            CleanupAndRelease();

            this.NavigationService?.Navigate(new Sticker());
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            countdownTimer?.Stop();
            SaveFinalImage();
        }
        #endregion

        #region Auto fill & remove last
        private List<string> GetFallbackPhotos()
        {
            if (PhotoPaths != null && PhotoPaths.Count > 0)
                return PhotoPaths;

            string originalsPath = @"C:\H2T\Originals";
            if (Directory.Exists(originalsPath))
            {
                HashSet<string> exts = new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png" };
                List<string> files = Directory.EnumerateFiles(originalsPath)
                    .Where(f => exts.Contains(Path.GetExtension(f)))
                    .OrderByDescending(File.GetCreationTime)
                    .Take(50)
                    .ToList();
                if (files.Count > 0) return files;
            }

            return new List<string>();
        }

        private void AutoFillEmptySlots()
        {
            List<string> candidates = GetFallbackPhotos();
            if (candidates.Count == 0) return;

            List<int> emptySlots = slotUsed.Where(kvp => !kvp.Value)
                                           .Select(kvp => kvp.Key)
                                           .OrderBy(k => k)
                                           .ToList();
            if (emptySlots.Count == 0) return;

            int idx = 0;
            foreach (int slot in emptySlots)
            {
                string path = candidates[idx % candidates.Count];
                FillSlotFromPath(slot, path);
                slotUsed[slot] = true;
                idx++;
            }
        }

        private void RemoveLastImage_Click(object sender, RoutedEventArgs e)
        {
            while (_assignHistory.Count > 0)
            {
                int lastSlot = _assignHistory[_assignHistory.Count - 1];
                _assignHistory.RemoveAt(_assignHistory.Count - 1);

                if (photoSlots.TryGetValue(lastSlot, out WpfImage? img))
                {
                    if (slotUsed.TryGetValue(lastSlot, out bool used) && used)
                    {
                        img.Source = null;
                        slotUsed[lastSlot] = false;
                        return;
                    }
                }
            }
        }
        #endregion

        #region RAM helpers (decode & crop) + cleanup
        // Đọc size gốc mà không decode full ảnh
        private static (int w, int h) GetImageSize(string path)
        {
            using FileStream fs = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            BitmapDecoder dec = BitmapDecoder.Create(fs, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
            BitmapFrame f = dec.Frames[0];
            return (f.PixelWidth, f.PixelHeight);
        }

        // Decode thumbnail nhỏ (đỡ RAM)
        private static BitmapImage LoadThumb(string path, int maxDim)
        {
            using FileStream fs = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            BitmapImage bmp = new();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.StreamSource = fs;
            bmp.DecodePixelWidth = maxDim; // giữ tỉ lệ, đủ cho cạnh dài
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }

        // Decode bitmap gần kích thước slot để RAM nhỏ + đủ nét cho crop/resize
        private static BitmapImage LoadScaledForSlot(string path, int targetW, int targetH)
        {
            (int ow, int oh) = GetImageSize(path);
            double srcRatio = (double)ow / oh;
            double tgtRatio = (double)targetW / targetH;

            using FileStream fs = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            BitmapImage bmp = new();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.StreamSource = fs;

            if (srcRatio > tgtRatio)
            {
                // cần chiều cao đủ lớn để sau khi crop ngang vẫn >= targetH
                bmp.DecodePixelHeight = (int)Math.Ceiling(targetH * SLOT_SCALE_MARGIN);
            }
            else
            {
                // cần chiều rộng đủ lớn để sau khi crop dọc vẫn >= targetW
                bmp.DecodePixelWidth = (int)Math.Ceiling(targetW * SLOT_SCALE_MARGIN);
            }

            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }

        // Crop theo tỉ lệ khung (lấy vùng giữa)
        private static BitmapSource CropToAspectRatio(BitmapSource source, int targetWidth, int targetHeight)
        {
            double sourceRatio = (double)source.PixelWidth / source.PixelHeight;
            double targetRatio = (double)targetWidth / targetHeight;

            int cropWidth = source.PixelWidth;
            int cropHeight = source.PixelHeight;

            if (sourceRatio > targetRatio) // ảnh quá rộng → cắt ngang
                cropWidth = (int)(source.PixelHeight * targetRatio);
            else                           // ảnh quá cao → cắt dọc
                cropHeight = (int)(source.PixelWidth / targetRatio);

            int x = (source.PixelWidth - cropWidth) / 2;
            int y = (source.PixelHeight - cropHeight) / 2;

            return new CroppedBitmap(source, new Int32Rect(x, y, cropWidth, cropHeight));
        }

        // Dọn mọi reference để GC thu hồi, compact LOH ở ranh giới phiên
        private void CleanupAndRelease()
        {
            try { countdownTimer?.Stop(); } catch { }

            // thumbnails
            try
            {
                foreach (UIElement child in ImageListPanel.Children)
                {
                    if (child is WpfImage im) im.Source = null;
                }
                ImageListPanel.Children.Clear();
            }
            catch { }

            // frame slots
            try
            {
                foreach (KeyValuePair<int, WpfImage> kv in photoSlots) kv.Value.Source = null;
                photoSlots.Clear();
                slotUsed.Clear();
                _assignHistory.Clear();
            }
            catch { }

            // background & canvas
            try { BackgroundImage.Source = null; } catch { }
            try { FrameCanvas.Children.Clear(); } catch { }

            // compact LOH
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
        #endregion
    }
}
