using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using App_Photobooth.Utils;

namespace App_Photobooth.Forms
{
    public partial class Layouts : Page
    {
        private int logoClickCount = 0;
        private DispatcherTimer? clickResetTimer;

        public Layouts()
        {
            InitializeComponent();
            this.Loaded += OnLoaded;
            this.Unloaded += OnUnloaded;
        }

        private void OnLoaded(object? sender, RoutedEventArgs e)
        {
            // set giá sau khi cây visual sẵn sàng
            loadPriceButton();

            if (clickResetTimer == null)
            {
                clickResetTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
                WeakEventManager<DispatcherTimer, EventArgs>.AddHandler(
                    clickResetTimer, nameof(DispatcherTimer.Tick), ClickResetTimer_Tick);
            }
        }

        private void OnUnloaded(object? sender, RoutedEventArgs e)
        {
            DispatcherTimer? t = clickResetTimer;
            if (t != null)
            {
                t.Stop(); // <- không NullRef nữa
                WeakEventManager<DispatcherTimer, EventArgs>.RemoveHandler(
                    t, nameof(DispatcherTimer.Tick), ClickResetTimer_Tick);
                clickResetTimer = null;
            }
        }

        private void ClickResetTimer_Tick(object? sender, EventArgs e)
        {
            logoClickCount = 0;
            clickResetTimer?.Stop();
        }

        private void loadPriceButton()
        {
            // đề phòng XAML chưa có 2 nút (tên lệch)
            if (Layout2x6Button != null && Layout4x6Button != null)
            {
                CultureInfo culture = new("vi-VN");
                Layout2x6Button.Content = $"{AppState.Instance.Price2x6First.ToString("N0", culture)} vnđ";
                Layout4x6Button.Content = $"{AppState.Instance.Price4x6First.ToString("N0", culture)} vnđ";
            }
        }

        private void Logo_MouseDown(object sender, MouseButtonEventArgs e)
        {
            logoClickCount++;
            if (clickResetTimer != null && !clickResetTimer.IsEnabled) clickResetTimer.Start();

            if (logoClickCount >= 5)
            {
                clickResetTimer?.Stop();
                logoClickCount = 0;

                // Điều hướng an toàn (NavigationService có thể null)
                if (NavigationService != null) NavigationService.Navigate(new PinEntry());
                else (Application.Current.MainWindow as MainWindow)?.MainFrame?.Navigate(new PinEntry());
            }
        }

        private void Layout2x6_Click(object sender, RoutedEventArgs e)
        {
            AppState.Instance.SetLayout("2x6");
            if (NavigationService != null) NavigationService.Navigate(new Frame());
            else (Application.Current.MainWindow as MainWindow)?.MainFrame?.Navigate(new Frame());
        }

        private void Layout4x6_Click(object sender, RoutedEventArgs e)
        {
            AppState.Instance.SetLayout("4x6");
            if (NavigationService != null) NavigationService.Navigate(new Frame());
            else (Application.Current.MainWindow as MainWindow)?.MainFrame?.Navigate(new Frame());
        }
    }
}
