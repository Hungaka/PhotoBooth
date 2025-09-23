using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using App_Photobooth.Utils;
namespace App_Photobooth.Forms
{
    /// <summary>
    /// Interaction logic for Payment.xaml
    /// </summary>
    public partial class Payment : Page
    {

        private int printCount = 1;
        private int amountReceived = 0;
        private bool _subscribed = false;
        private bool _isCompleting = false; // chặn chạy End/Navigate nhiều lần
        private string layout = "4x6"; // Lấy layout từ AppState
        private int pricePerPrint2x6First = 0; // Lấy giá 2x6 đầu tiên
        private int pricePerPrint2x6Extra = 0; // Lấy giá 2x6 tiếp theo
        private int pricePerPrint4x6First = 0; // Lấy giá 4x6 đầu tiên
        private int pricePerPrint4x6Extra = 0; // Lấy giá 4x6 tiếp theo
        private DispatcherTimer countdownTimer;
        private int remainingSeconds = 120; // ví dụ: 30 giây
        private bool _enabledLocal = false;

        public Payment()
        {
            InitializeComponent();
            // ✅ reset state mỗi lần vào trang
            amountReceived = 0;
            printCount = 2;
            if (PaymentProgressBar != null)
            {
                PaymentProgressBar.Value = 0;
                PaymentProgressBar.Maximum = 1; // tránh 0
            }
            StartCountdown();
            //App.BillAcceptorInstance.OnBillReceived -= BillAcceptor_OnBillReceived; // tránh trùng
            //App.BillAcceptorInstance.OnBillReceived += BillAcceptor_OnBillReceived; // đăng ký 1 lần
            //App.BillAcceptorInstance.EnableBill();
            //UpdatePaymentDisplay();
            //EndPayment();
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            Console.WriteLine($"1. EnabledLocal: {_enabledLocal} - Subscribed: {_subscribed}");
            layout = string.IsNullOrWhiteSpace(AppState.Instance.Layout) ? "4x6" : AppState.Instance.Layout;
            pricePerPrint2x6First = AppState.Instance.Price2x6First;
            pricePerPrint2x6Extra = AppState.Instance.Price2x6Extra;
            pricePerPrint4x6First = AppState.Instance.Price4x6First;
            pricePerPrint4x6Extra = AppState.Instance.Price4x6Extra;
            if (!_subscribed)
            {
                App.BillAcceptorInstance.OnBillReceived += BillAcceptor_OnBillReceived;
                _subscribed = true;
            }
            if (!_enabledLocal)
            {
                Console.WriteLine("Enable Bill");
                App.BillAcceptorInstance.EnableBill();
                _enabledLocal = true;
            }
            _ = UpdatePaymentDisplay();
            //EndPayment();
        }

        private void Page_Unloaded(object sender, RoutedEventArgs e)
        {
            // luôn ngắt trước khi rời trang
            SafeDisableAndUnsubscribe();
            countdownTimer?.Stop();
        }

        private void SafeDisableAndUnsubscribe()
        {
            try
            {
                if (_enabledLocal) { App.BillAcceptorInstance.DisableBill(); _enabledLocal = false; }
            }
            catch { /* ignore */ }

            if (_subscribed)
            {
                try { App.BillAcceptorInstance.OnBillReceived -= BillAcceptor_OnBillReceived; }
                catch { /* ignore */ }
                _subscribed = false;
            }
        }


        private void StartCountdown()
        {
            countdownTimer = new DispatcherTimer();
            countdownTimer.Interval = TimeSpan.FromSeconds(1);
            countdownTimer.Tick += (s, e) =>
            {
                remainingSeconds--;
                if (remainingSeconds <= 0)
                {
                    countdownTimer.Stop();
                    HandleSessionTimeout();
                }
            };
            countdownTimer.Start();
        }

        private async void EndPayment()
        {
            await Task.Delay(1000); // chờ thêm 1s trước khi gọi DisableBill
            StatusText.Text = "Đã nhận đủ tiền. Đang xử lý...";
            StatusText.Foreground = new SolidColorBrush(Colors.Green);
            AppState.Instance.TotalAmount = 10000; // Lưu tổng số tiền vào AppState
            AppState.Instance.TotalPhotos = 1; // Lưu số bản in vào AppState
            await Task.Delay(1000);
            AppState.Instance.selectCamera = 0;
            this.NavigationService?.Navigate(new Capture());
            //this.NavigationService?.Navigate(new ChooseCamera());
        }

        private void HandleSessionTimeout()
        {
            SafeDisableAndUnsubscribe();
            this.NavigationService?.Navigate(new Layouts());
        }

        private void BillAcceptor_OnBillReceived(int value)
        {
            // Đảm bảo cập nhật UI trong thread UI
            Dispatcher.Invoke(() =>
            {
                AddMoney(value);
            });
        }


        private void IncreasePrintCount_Click(object sender, RoutedEventArgs e)
        {
            if (layout == "2x6")
                printCount += 2;
            else
                printCount++;

            UpdatePaymentDisplay();
        }

        private void DecreasePrintCount_Click(object sender, RoutedEventArgs e)
        {
            if (layout == "2x6" && printCount > 2)
                printCount -= 2;
            else if (layout == "4x6" && printCount > 2)
                printCount--;

            UpdatePaymentDisplay();
        }


        /// <summary>
        /// Gọi hàm này khi nhận thêm tiền vào máy.
        /// Ví dụ: khi nhận 20000đ, gọi: AddMoney(20000);
        /// </summary>
        /// <param name="amount"></param>
        public void AddMoney(int amount)
        {
            amountReceived += amount;
            UpdatePaymentDisplay();
        }

        private async Task UpdatePaymentDisplay()
        {
            int totalPrice = 0;

            if (amountReceived > 0)
            {
                // ẩn nút tăng giảm
                IncreasePrintButton.Visibility = Visibility.Collapsed;
                DecreasePrintButton.Visibility = Visibility.Collapsed;
                CancelButton.Visibility = Visibility.Collapsed;
                EnterButton.Visibility = Visibility.Collapsed;
            }

            if (layout == "2x6")
            {
                // Ép số bản in là bội số của 2
                if (printCount % 2 != 0)
                {
                    printCount++; // tự động làm tròn lên
                }

                totalPrice = printCount >= 1
                    ? pricePerPrint2x6First + (printCount / 2 - 1) * pricePerPrint2x6Extra
                    : 0;
            }
            else if (layout == "4x6")
            {
                if (printCount == 2)
                {
                    totalPrice = pricePerPrint4x6First;
                }
                else
                {
                    totalPrice = pricePerPrint4x6First + (printCount - 2) * pricePerPrint4x6Extra;
                }
            }

            int amountRemaining = totalPrice - amountReceived;
            if (amountRemaining < 0) amountRemaining = 0;

            PrintCountText.Text = printCount.ToString();
            TotalAmountText.Text = $"{totalPrice:N0}đ";
            ReceivedAmountText.Text = $"{amountReceived:N0}đ";
            RemainingAmountText.Text = $"{amountRemaining:N0}đ";

            PaymentProgressBar.Maximum = totalPrice;
            PaymentProgressBar.Value = amountReceived;

            if (amountReceived >= totalPrice)
            {
                if (_isCompleting) return;      // ⛔ đã vào nhánh hoàn tất rồi
                _isCompleting = true;
                await Task.Delay(100); // chờ thêm 1s trước khi gọi DisableBill
                SafeDisableAndUnsubscribe();  // ✅ chắc chắn tắt & gỡ sự kiện trước khi navigate
                StatusText.Text = "Đã nhận đủ tiền. Đang xử lý...";
                StatusText.Foreground = new SolidColorBrush(Colors.Green);
                AppState.Instance.TotalAmount = totalPrice; // Lưu tổng số tiền vào AppState
                Console.WriteLine($"Số lượng bản in sau thanh toán: {printCount}");
                AppState.Instance.TotalPhotos = printCount; // Lưu số bản in vào AppState
                await Task.Delay(1000);
                AppState.Instance.selectCamera = 0;
                this.NavigationService?.Navigate(new Capture());
                //this.NavigationService?.Navigate(new ChooseCamera());
            }
            else
            {
                StatusText.Text = "Tiếp tục nạp tiền cho đến khi đủ số tiền yêu cầu";
                StatusText.Foreground = new SolidColorBrush(Colors.Gray);
            }
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            SafeDisableAndUnsubscribe();
            NavigationService?.GoBack();
        }

        // === Thêm vào trong class Payment ===
        private int ComputeTotalPrice()
        {
            int totalPrice = 0;

            if (layout == "2x6")
            {
                // Ép số bản in là bội số của 2
                int pc = printCount;
                if (pc % 2 != 0) pc++; // tự làm tròn lên

                totalPrice = pc >= 2
                    ? pricePerPrint2x6First + (pc / 2 - 1) * pricePerPrint2x6Extra
                    : 0;
            }
            else // "4x6"
            {
                if (printCount <= 2)
                    totalPrice = pricePerPrint4x6First;
                else
                    totalPrice = pricePerPrint4x6First + (printCount - 2) * pricePerPrint4x6Extra;
            }

            return totalPrice;
        }


        // === Sửa lại handler Enter ===
        private void EnterButton_Click(object sender, RoutedEventArgs e)
        {
            // Giả lập nạp đủ số còn thiếu
            int totalPrice = ComputeTotalPrice();
            int remaining = totalPrice - amountReceived;
            if (remaining > 0)
            {
                AddMoney(remaining); // AddMoney(int)
            }
            // nếu đã đủ tiền, UpdatePaymentDisplay() sẽ tự kích hoạt nhánh hoàn tất
        }

    }
}
