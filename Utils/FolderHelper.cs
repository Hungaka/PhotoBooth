using System.IO;
using System.Text.Json;
using App_Photobooth.Models;

namespace App_Photobooth.Utils
{
    public static class FolderHelper
    {
        private static string settingsPath = @"C:\H2T\Settings\settings.json";

        public static void EnsureFoldersExist()
        {
            string basePath = @"C:\H2T";
            string[] subFolders = { "Frames", "Originals", "Prints", "Stickers", "Videos", "Settings" };

            // Tạo thư mục gốc H2T nếu chưa có
            if (!Directory.Exists(basePath))
                Directory.CreateDirectory(basePath);

            // Tạo các thư mục con trong H2T
            foreach (string folder in subFolders)
            {
                string subPath = Path.Combine(basePath, folder);
                if (!Directory.Exists(subPath))
                    Directory.CreateDirectory(subPath);
            }

            // Tạo thêm thư mục 2x6 và 4x6 trong H2T\Frames
            string framesPath = Path.Combine(basePath, "Frames");
            string[] layoutFolders = { "2x6", "4x6" };
            foreach (string layout in layoutFolders)
            {
                string layoutPath = Path.Combine(framesPath, layout);
                if (!Directory.Exists(layoutPath))
                    Directory.CreateDirectory(layoutPath);
            }

            // Kiểm tra và tạo file settings.json nếu chưa có
            string settingsFolder = Path.Combine(basePath, "Settings");
            string settingsFilePath = Path.Combine(settingsFolder, "settings.json");

            string settingsPath = Path.Combine(basePath, "Settings", "settings.json");
            if (!File.Exists(settingsFilePath))
            {
                var defaultSettings = new
                {
                    Price2x6First = 50000,
                    Price2x6Extra = 10000,
                    Price4x6First = 70000,
                    Price4x6Extra = 10000,
                    FirstShotDelay = 10,
                    OtherShotDelay = 10,
                    PinCode = "1234", // Mã PIN mặc định
                    ScalePercent = 100, // Tỷ lệ mặc định
                    offsetX = 0,
                    offsetY = 0,
                };
                string json = System.Text.Json.JsonSerializer.Serialize(defaultSettings, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(settingsFilePath, json);
                Console.WriteLine("[Init] Đã tạo file settings.json mặc định.");
            }
            else
            {
                try
                {
                    string json = File.ReadAllText(settingsPath);
                    AppSettings? settings = JsonSerializer.Deserialize<AppSettings>(json);
                    if (settings != null)
                    {
                        AppState.Instance.Price2x6First = settings.Price2x6First;
                        AppState.Instance.Price2x6Extra = settings.Price2x6Extra;
                        AppState.Instance.Price4x6First = settings.Price4x6First;
                        AppState.Instance.Price4x6Extra = settings.Price4x6Extra;
                        AppState.Instance.FirstShotDelay = settings.FirstShotDelay;
                        AppState.Instance.OtherShotDelay = settings.OtherShotDelay;
                        AppState.Instance.PinCode = settings.PinCode;
                        AppState.Instance.ScalePercent = settings.ScalePercent;
                        AppState.Instance.OffsetX = settings.offsetX;
                        AppState.Instance.OffsetY = settings.offsetY;

                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine("[Error] Lỗi đọc settings: " + ex.Message);
                }
            }
        }

        public static void SaveAppStateToJson()
        {
            AppSettings settings = new()
            {
                Price2x6First = AppState.Instance.Price2x6First,
                Price2x6Extra = AppState.Instance.Price2x6Extra,
                Price4x6First = AppState.Instance.Price4x6First,
                Price4x6Extra = AppState.Instance.Price4x6Extra,
                FirstShotDelay = AppState.Instance.FirstShotDelay,
                OtherShotDelay = AppState.Instance.OtherShotDelay,
                PinCode = AppState.Instance.PinCode,
                ScalePercent = AppState.Instance.ScalePercent,
                offsetX = AppState.Instance.OffsetX,
                offsetY = AppState.Instance.OffsetY
            };

            string json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });

            // Tạo thư mục nếu chưa có
            Directory.CreateDirectory(Path.GetDirectoryName(settingsPath)!);

            File.WriteAllText(settingsPath, json);
            Console.WriteLine("[AppState] Đã lưu settings vào file JSON.");
        }
    }
}
