namespace App_Photobooth.Models
{
    public class RevenueSummary
    {
        public int TotalRevenue { get; set; }
        public int TodayRevenue { get; set; }
        public int ThisMonthRevenue { get; set; }

        public List<(string Month, int Revenue)> MonthlyRevenue { get; set; } = new();
        public List<(string Day, int Revenue)> DailyRevenueInCurrentMonth { get; set; } = new();
    }
    public class RevenueItem
    {
        public string? Month { get; set; }
        public string? Day { get; set; }
        public int Revenue { get; set; }
    }

}
