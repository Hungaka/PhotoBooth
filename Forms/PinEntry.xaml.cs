using System.Windows;
using System.Windows.Controls;
using App_Photobooth.Utils;

namespace App_Photobooth.Forms
{
    /// <summary>
    /// Interaction logic for PinEntry.xaml
    /// </summary>
    public partial class PinEntry : Page
    {
        private string currentPin = "";
        private string pinCode = AppState.Instance.PinCode; // Lấy mã PIN từ AppState

        public PinEntry()
        {
            InitializeComponent();
        }

        private void Digit_Click(object sender, RoutedEventArgs e)
        {
            if (currentPin.Length >= 6) return; // Giới hạn PIN 6 số

            Button btn = sender as Button;
            currentPin += btn.Content.ToString();
            UpdatePinDisplay();
        }

        private void Backspace_Click(object sender, RoutedEventArgs e)
        {
            if (currentPin.Length > 0)
            {
                currentPin = currentPin[..^1];
                UpdatePinDisplay();
            }
        }

        private void UpdatePinDisplay()
        {
            PinDisplay.Text = new string('●', currentPin.Length);
        }

        private void Enter_Click(object sender, RoutedEventArgs e)
        {
            SubmitPin(); // Gọi hàm xác thực
        }

        // Thêm nút xác nhận nếu muốn xử lý PIN
        private void SubmitPin()
        {
            Console.WriteLine($"Đang kiểm tra mã PIN: {currentPin} so với {pinCode}");
            if (currentPin == pinCode) // ví dụ
            {
                //MessageBox.Show("Đúng mã PIN!");
                this.NavigationService?.Navigate(new Revenue());

            }
            else
            {
                MessageBox.Show("Sai mã PIN!");
                currentPin = "";
                UpdatePinDisplay();
            }
        }
    }
}
