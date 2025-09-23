using System;
using System.IO;

namespace App_Photobooth.Utils
{
    public static class CleanupService
    {
        private static System.Timers.Timer? _timer;

        /// <summary>
        /// Gọi một lần khi app khởi động để chạy ngay và lặp lại mỗi 1 ngày.
        /// </summary>
        public static void Start()
        {
            // Chạy dọn lần đầu
            CleanupOldFiles();

            // Lên lịch mỗi 24h
            _timer = new System.Timers.Timer(TimeSpan.FromDays(1).TotalMilliseconds);
            _timer.AutoReset = true;
            _timer.Elapsed += (s, e) => CleanupOldFiles();
            _timer.Enabled = true;
        }

        private static void CleanupOldFiles()
        {
            string[] folders =
            {
                @"C:\H2T\Originals",
                @"C:\H2T\Prints",
                @"C:\H2T\Videos"
            };

            // Dùng UTC để ổn định so với thay đổi múi giờ/ DST
            DateTime thresholdUtc = DateTime.UtcNow.AddDays(-2);

            foreach (var folder in folders)
            {
                if (!Directory.Exists(folder)) continue;

                foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
                {
                    try
                    {
                        var lastWriteUtc = File.GetLastWriteTimeUtc(file);
                        if (lastWriteUtc < thresholdUtc)
                        {
                            File.Delete(file);
                            Console.WriteLine($"[Cleanup] Đã xoá: {file}");
                        }
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"[Cleanup Error] {file} - {ex.Message}");
                    }
                }
            }
        }
    }
}
