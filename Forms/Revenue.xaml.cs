using System.Windows;
using System.Windows.Controls;
using App_Photobooth.Database;
using App_Photobooth.Models;
namespace App_Photobooth.Forms
{
    public partial class Revenue : Page
    {
        public Revenue()
        {
            InitializeComponent();
            LoadRevenueData();
        }

        private void LoadRevenueData()
        {
            Models.RevenueSummary summary = SqliteHelper.GetRevenueSummary();

            TotalRevenueText.Text = $"{summary.TotalRevenue:N0}đ";
            TodayRevenueText.Text = $"{summary.TodayRevenue:N0}đ";
            ThisMonthRevenueText.Text = $"{summary.ThisMonthRevenue:N0}đ";

            // Danh sách tháng
            List<RevenueItem> monthlyItems = new();
            foreach ((string month, int revenue) in summary.MonthlyRevenue)
            {
                // Format "2025-08" -> "08-2025"
                if (DateTime.TryParseExact(month, "yyyy-MM", null, System.Globalization.DateTimeStyles.None, out DateTime dt))
                {
                    string formatted = dt.ToString("MM-yyyy"); // Kết quả: "08-2025"
                    monthlyItems.Add(new RevenueItem { Month = formatted, Revenue = revenue });
                }
                else
                {
                    // Fallback nếu có lỗi
                    monthlyItems.Add(new RevenueItem { Month = month, Revenue = revenue });
                }
            }
            MonthlyList.ItemsSource = monthlyItems;

            // In ra để kiểm tra
            foreach (RevenueItem item in monthlyItems)
            {
                Console.WriteLine(item.Month);  // Bạn sẽ thấy: 08-2025
            }


            // Danh sách từng ngày trong tháng
            List<RevenueItem> dailyItems = new();
            foreach ((string day, int revenue) in summary.DailyRevenueInCurrentMonth)
            {
                dailyItems.Add(new RevenueItem { Day = day, Revenue = revenue });
            }
            DailyList.ItemsSource = dailyItems;
        }

        private void SettingsButton_Click(object sender, RoutedEventArgs e)
        {
            this.NavigationService?.Navigate(new Setting());
        }

        private void ExitAdminButton_Click(object sender, RoutedEventArgs e)
        {
            // Ví dụ: quay về trang chọn layout
            NavigationService?.Navigate(new Layouts());
        }
    }
}
