using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using App_Photobooth.Utils;

namespace App_Photobooth.Forms
{
    public partial class Frame : Page
    {
        private string layout;
        private string framesRoot;
        private Border selectedBorder = null;
        private string selectedFramePath = null;

        // RAM optimization
        private const int PREVIEW_DECODE_HEIGHT = 160; // đúng bằng chiều cao Image thumbnail
        private static readonly SolidColorBrush s_borderBrush = new((Color)ColorConverter.ConvertFromString("#111"));
        private static readonly SolidColorBrush s_bgBrush = new((Color)ColorConverter.ConvertFromString("#FFF"));

        private CancellationTokenSource _loadCts;

        public Frame()
        {
            InitializeComponent();

            layout = AppState.Instance.Layout;
            framesRoot = System.IO.Path.Combine(@"C:\H2T\Frames", layout);

            // load khi trang đã hiển thị để UI không bị chặn
            this.Loaded += async (_, __) => await LoadFramesAsync();
            this.Unloaded += (_, __) => CleanupAndRelease();
        }

        private async Task LoadFramesAsync()
        {
            // hủy lần load trước (nếu có)
            _loadCts?.Cancel();
            _loadCts = new CancellationTokenSource();
            CancellationToken token = _loadCts.Token;

            // clear cũ (nếu reload)
            FrameListPanel.Children.Clear();

            if (!Directory.Exists(framesRoot)) return;

            int created = 0;
            foreach (string dir in Directory.EnumerateDirectories(framesRoot))
            {
                token.ThrowIfCancellationRequested();

                string previewPath = System.IO.Path.Combine(dir, "preview.png");
                if (!File.Exists(previewPath)) continue;

                BitmapImage thumb = null;
                try
                {
                    thumb = LoadBitmapThumb(previewPath, PREVIEW_DECODE_HEIGHT);
                }
                catch { /* bỏ item lỗi */ }

                if (thumb == null) continue;

                // tạo UI element trên UI thread
                Border border = await Dispatcher.InvokeAsync(() =>
                {
                    Image image = new()
                    {
                        Width = 100,
                        Height = 160,
                        Margin = new Thickness(5),
                        Source = thumb,
                        Stretch = Stretch.Uniform
                    };
                    RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.LowQuality);

                    Border b = new()
                    {
                        Width = 180,
                        Height = 240,
                        Margin = new Thickness(15),
                        CornerRadius = new CornerRadius(15),
                        BorderThickness = new Thickness(2),
                        BorderBrush = s_borderBrush,
                        Background = s_bgBrush,
                        Effect = new DropShadowEffect
                        {
                            Color = s_borderBrush.Color,
                            Direction = 0,
                            ShadowDepth = 0,
                            BlurRadius = 20,
                            Opacity = 0.8
                        },
                        Cursor = Cursors.Hand,
                        Tag = dir,
                        Child = image
                    };

                    b.RenderTransformOrigin = new Point(0.5, 0.5);
                    b.RenderTransform = new ScaleTransform(1.0, 1.0);
                    b.MouseLeftButtonUp += Frame_Selected;

                    FrameListPanel.Children.Add(b);
                    return b;
                });

                created++;
                // Nhường UI mỗi 48 item để tránh stutter (không tăng RAM)
                if (created % 48 == 0)
                    await Task.Yield();
            }
        }

        // Decode ảnh đúng cỡ dùng (thay vì load full)
        private static BitmapImage LoadBitmapThumb(string path, int targetDecodeHeight)
        {
            BitmapImage bmp = new();
            using (FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;      // đọc xong bỏ lock
                bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile; // nhẹ hơn
                bmp.StreamSource = stream;
                bmp.DecodePixelHeight = targetDecodeHeight;      // giữ tỉ lệ theo chiều cao
                bmp.EndInit();
            }
            bmp.Freeze(); // share giữa nhiều Image
            return bmp;
        }

        private void Frame_Selected(object sender, MouseButtonEventArgs e)
        {
            if (sender is Border clickedBorder && clickedBorder.Tag is string selectedFolder)
            {
                // Hủy highlight cũ
                if (selectedBorder != null && selectedBorder != clickedBorder)
                {
                    if (selectedBorder.RenderTransform is ScaleTransform oldScale)
                    {
                        oldScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                        oldScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                        oldScale.ScaleX = 1.0;
                        oldScale.ScaleY = 1.0;
                    }

                    if (selectedBorder.BorderBrush is SolidColorBrush oldBrush)
                        oldBrush.BeginAnimation(SolidColorBrush.ColorProperty, null);

                    selectedBorder.BorderBrush = s_borderBrush;
                    selectedBorder.Effect = null;
                }

                // Highlight mới (glow + scale)
                AnimateGlow(clickedBorder, (Color)ColorConverter.ConvertFromString("#FF66FF"),
                                        (Color)ColorConverter.ConvertFromString("#D94BFF"));
                AnimateScale(clickedBorder, 1.1);

                selectedBorder = clickedBorder;
                selectedFramePath = selectedFolder;
                ConfirmButton.Visibility = Visibility.Visible;
            }
        }

        private static void AnimateScale(Border border, double toScale)
        {
            DoubleAnimation scaleX = new()
            {
                To = toScale,
                Duration = TimeSpan.FromMilliseconds(200),
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            DoubleAnimation scaleY = new()
            {
                To = toScale,
                Duration = TimeSpan.FromMilliseconds(200),
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };

            if (border.RenderTransform is ScaleTransform transform)
            {
                transform.BeginAnimation(ScaleTransform.ScaleXProperty, scaleX);
                transform.BeginAnimation(ScaleTransform.ScaleYProperty, scaleY);
            }
        }

        private static void AnimateGlow(Border border, Color fromColor, Color toColor)
        {
            // Hủy animation cũ nếu có
            if (border.BorderBrush is SolidColorBrush old)
                old.BeginAnimation(SolidColorBrush.ColorProperty, null);

            ColorAnimation colorAnimation = new()
            {
                From = fromColor,
                To = toColor,
                Duration = new Duration(TimeSpan.FromSeconds(1)),
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever
            };

            SolidColorBrush glowBrush = new(fromColor);
            border.BorderBrush = glowBrush;
            glowBrush.BeginAnimation(SolidColorBrush.ColorProperty, colorAnimation);

            border.Effect = new DropShadowEffect
            {
                Color = toColor,
                Direction = 0,
                ShadowDepth = 0,
                BlurRadius = 25,
                Opacity = 1
            };
        }

        private void ConfirmButton_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(selectedFramePath)) return;

            string sessionId = SessionHelper.GenerateSessionId();
            AppState.Instance.SetFramePath(selectedFramePath);
            AppState.Instance.SetSessionId(sessionId);

            CleanupAndRelease();
            this.NavigationService?.Navigate(new Payment());
        }

        private void BackButton_Click(object sender, RoutedEventArgs e)
        {
            CleanupAndRelease();
            NavigationService?.GoBack();
        }

        private void CleanupAndRelease()
        {
            try { _loadCts?.Cancel(); } catch { }

            try
            {
                // Ngắt animation & thả nguồn ảnh
                foreach (Border child in FrameListPanel.Children.OfType<Border>())
                {
                    if (child.BorderBrush is SolidColorBrush sb)
                        sb.BeginAnimation(SolidColorBrush.ColorProperty, null);

                    if (child.RenderTransform is ScaleTransform st)
                    {
                        st.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                        st.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                    }

                    if (child.Child is Image img)
                    {
                        img.Source = null; // thả ref tới BitmapImage
                        child.Child = null;
                    }

                    child.Effect = null;
                }
                FrameListPanel.Children.Clear();
            }
            catch { }

            selectedBorder = null;
            selectedFramePath = null;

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
    }
}
