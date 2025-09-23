using System.Data.SQLite;
using App_Photobooth.Models;

namespace App_Photobooth.Database
{
    internal class SqliteHelper
    {
        private static string dbFile = "store.db";
        private static string connectionString = $"Data Source={dbFile};Version=3;";

        public static SQLiteConnection GetConnection()
        {
            SQLiteConnection conn = new(connectionString);
            conn.Open();
            return conn;
        }

        public static void EnsureTablesExist(string connectionString)
        {
            using SQLiteConnection conn = new(connectionString);
            conn.Open();

            using SQLiteCommand cmd = conn.CreateCommand();
            cmd.CommandText = @"
            -- Table: Fileitems
            CREATE TABLE IF NOT EXISTS Fileitems (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                FileName TEXT NOT NULL,
                FileType TEXT NOT NULL,
                DateCreated DATETIME,
                SessionId TEXT NOT NULL,
                UploadStatus BOOLEAN DEFAULT 0
            );

            -- Table: Transactions
            CREATE TABLE IF NOT EXISTS Transactions (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                SessionId TEXT NOT NULL,
                TotalAmount INTEGER NOT NULL,
                TotalImages INTEGER NOT NULL,
                DateCreated DATETIME
            );";
            cmd.ExecuteNonQuery();
            Console.WriteLine("[DB] Tables checked and created if not exist.");
        }

        public static void AddNewFileItem(string fileName, string fileType, string sessionId)
        {
            // 
            using SQLiteConnection conn = GetConnection();
            using SQLiteCommand cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT INTO Fileitems (FileName, FileType, SessionId, DateCreated) VALUES (@FileName, @FileType, @SessionId, datetime('now', '+7 hours'))";
            cmd.Parameters.AddWithValue("@FileName", fileName);
            cmd.Parameters.AddWithValue("@FileType", fileType);
            cmd.Parameters.AddWithValue("@SessionId", sessionId);
            cmd.ExecuteNonQuery();
        }

        public static void UpdateFileItemUploadStatus(string fileName, bool status)
        {
            using SQLiteConnection conn = GetConnection();
            using SQLiteCommand cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE Fileitems SET UploadStatus = @UploadStatus WHERE FileName = @FileName";
            cmd.Parameters.AddWithValue("@UploadStatus", status == true ? 1 : 0);
            cmd.Parameters.AddWithValue("@FileName", fileName);
            cmd.ExecuteNonQuery();
        }

        public static void AddNewTransaction(string sessionId, int totalAmount, int totalImages)
        {
            using SQLiteConnection conn = GetConnection();
            using SQLiteCommand cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT INTO Transactions (SessionId, TotalAmount, TotalImages, DateCreated) VALUES (@SessionId, @TotalAmount, @TotalImages, datetime('now', '+7 hours'))";
            cmd.Parameters.AddWithValue("@SessionId", sessionId);
            cmd.Parameters.AddWithValue("@TotalAmount", totalAmount);
            cmd.Parameters.AddWithValue("@TotalImages", totalImages);
            cmd.ExecuteNonQuery();
        }

        // hàm lấy doanh thu theo ngày, tháng, tổng
        public static RevenueSummary GetRevenueSummary()
        {
            RevenueSummary summary = new();

            using SQLiteConnection conn = GetConnection();

            // Tổng doanh thu
            using (SQLiteCommand cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT SUM(TotalAmount) FROM Transactions";
                object result = cmd.ExecuteScalar();
                summary.TotalRevenue = result != DBNull.Value ? Convert.ToInt32(result) : 0;
            }

            // Doanh thu hôm nay
            using (SQLiteCommand cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
            SELECT SUM(TotalAmount)
            FROM Transactions
            WHERE DATE(DateCreated) = DATE('now', '+7 hours')";
                object result = cmd.ExecuteScalar();
                summary.TodayRevenue = result != DBNull.Value ? Convert.ToInt32(result) : 0;
            }

            // Doanh thu từng tháng
            using (SQLiteCommand cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
            SELECT STRFTIME('%Y-%m', DateCreated) AS Month, SUM(TotalAmount) AS Revenue
            FROM Transactions
            GROUP BY STRFTIME('%Y-%m', DateCreated)
            ORDER BY Month DESC";

                using SQLiteDataReader reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    string month = reader["Month"].ToString() ?? "";
                    int revenue = Convert.ToInt32(reader["Revenue"]);
                    summary.MonthlyRevenue.Add((month, revenue));
                }
            }

            // Doanh thu tháng hiện tại
            using (SQLiteCommand cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
            SELECT SUM(TotalAmount)
            FROM Transactions
            WHERE STRFTIME('%Y-%m', DateCreated) = STRFTIME('%Y-%m', 'now', '+7 hours')";
                object result = cmd.ExecuteScalar();
                summary.ThisMonthRevenue = result != DBNull.Value ? Convert.ToInt32(result) : 0;
            }

            // Danh sách doanh thu theo từng ngày trong tháng hiện tại
            using (SQLiteCommand cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
            SELECT STRFTIME('%d/%m', DateCreated) AS Day, SUM(TotalAmount) AS Revenue
            FROM Transactions
            WHERE STRFTIME('%Y-%m', DateCreated) = STRFTIME('%Y-%m', 'now', '+7 hours')
            GROUP BY DATE(DateCreated)
            ORDER BY DATE(DateCreated) ASC";

                using SQLiteDataReader reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    string day = reader["Day"].ToString() ?? "";
                    int revenue = Convert.ToInt32(reader["Revenue"]);
                    summary.DailyRevenueInCurrentMonth.Add((day, revenue));
                }
            }

            return summary;
        }

        public static List<FileItem> GetPendingUploads()
        {
            List<FileItem> items = new();
            using SQLiteConnection conn = GetConnection();
            using (SQLiteCommand cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"SELECT id, FileName, FileType, SessionId FROM Fileitems WHERE UploadStatus = 0";
                using SQLiteDataReader reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    items.Add(new FileItem
                    {
                        Id = reader.GetInt32(0),
                        FileName = reader.GetString(1),
                        FileType = reader.GetString(2),
                        SessionId = reader.GetString(3)
                    });
                }
                return items;
            }
        }

        public static void DeleteFileItem(string FileName)
        {
            using SQLiteConnection conn = GetConnection();
            using SQLiteCommand cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM Fileitems WHERE FileName = @FileName";
            cmd.Parameters.AddWithValue("@FileName", FileName);
            cmd.ExecuteNonQuery();
        }

    }
}
