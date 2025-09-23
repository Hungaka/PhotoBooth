using System.Drawing;
using System.Drawing.Printing;
using System.IO;

public class ImagePrinter
{
    public string Printer2x6 { get; set; } = "DS-RX1-2x6";
    public string Printer4x6 { get; set; } = "DS-RX1";
    public double ScalePercent { get; set; } = 100;
    public int OffsetX { get; set; } = 0;     // đơn vị: 1/100 inch (GraphicsUnit.Display)
    public int OffsetY { get; set; } = 0;
    public bool Landscape { get; set; } = false;

    public void Print4x6(string imagePath, short copies = 1)
    {
        Console.WriteLine($"Đang in ảnh 4x6: {imagePath} với {copies} bản sao");
        if (!File.Exists(imagePath))
        {
            Console.WriteLine("Không tìm thấy ảnh: " + imagePath);
            return;
        }

        using FileStream fs = File.OpenRead(imagePath);              // ✅ Không copy toàn bộ file vào RAM
        using Image imageToPrint = Image.FromStream(fs);        // Giữ stream mở đến khi in xong

        using PrintDocument pd = new();
        if (!string.IsNullOrWhiteSpace(Printer4x6))
            pd.PrinterSettings.PrinterName = Printer4x6;

        pd.PrinterSettings.Copies = copies;
        pd.DefaultPageSettings.Landscape = Landscape;
        pd.OriginAtMargins = false; // ta tự canh theo MarginBounds

        PrintPageEventHandler handler = (sender, e) =>
        {
            // 4x6 inches = 400x600 Display units (1/100 inch)
            int baseWidth = Landscape ? 600 : 400;
            int baseHeight = Landscape ? 400 : 600;

            double scale = Math.Max(0.01, ScalePercent / 100.0);
            int targetWidth = (int)Math.Round(baseWidth * scale);
            int targetHeight = (int)Math.Round(baseHeight * scale);

            Rectangle bounds = e.MarginBounds;
            int drawX = bounds.Left + (bounds.Width - targetWidth) / 2 + OffsetX;
            int drawY = bounds.Top + (bounds.Height - targetHeight) / 2 + OffsetY;

            e.Graphics.PageUnit = GraphicsUnit.Display;
            e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            e.Graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
            e.Graphics.CompositingQuality = System.Drawing.Drawing2D.CompositingQuality.HighQuality;

            e.Graphics.DrawImage(imageToPrint, new Rectangle(drawX, drawY, targetWidth, targetHeight));
            e.HasMorePages = false;
        };

        pd.PrintPage += handler;
        try
        {
            pd.Print(); // đồng bộ: trả về khi job đã spool xong -> an toàn để dispose
        }
        finally
        {
            pd.PrintPage -= handler; // ✅ tháo event để không giữ tham chiếu
        }
    }

    public void Print2x6(string imagePath, short copies = 1)
    {
        Console.WriteLine($"Đang in ảnh 2x6: {imagePath} với {copies} bản sao");
        if (!File.Exists(imagePath))
        {
            Console.WriteLine("Không tìm thấy ảnh: " + imagePath);
            return;
        }

        using FileStream fs = File.OpenRead(imagePath);          // ✅ Không copy vào MemoryStream
        using Image original = Image.FromStream(fs);

        using PrintDocument pd = new();
        if (!string.IsNullOrWhiteSpace(Printer2x6))
            pd.PrinterSettings.PrinterName = Printer2x6;

        pd.PrinterSettings.Copies = copies;
        pd.DefaultPageSettings.Landscape = Landscape;
        pd.OriginAtMargins = false;

        PrintPageEventHandler handler = (sender, e) =>
        {
            // Tờ 4x6 chứa 2 strip 2x6 -> vẽ 2 ảnh cạnh nhau
            int baseWidth = Landscape ? 600 : 400;
            int baseHeight = Landscape ? 400 : 600;

            double scale = Math.Max(0.01, ScalePercent / 100.0);
            int targetWidth = (int)Math.Round(baseWidth * scale);
            int targetHeight = (int)Math.Round(baseHeight * scale);

            // Mỗi strip chiếm nửa chiều ngang
            int singleWidth = Math.Max(1, targetWidth / 2);
            int singleHeight = targetHeight;

            Rectangle bounds = e.MarginBounds;
            int drawX = bounds.Left + (bounds.Width - targetWidth) / 2 + OffsetX;
            int drawY = bounds.Top + (bounds.Height - targetHeight) / 2 + OffsetY;

            Rectangle rectLeft = new(drawX, drawY, singleWidth, singleHeight);
            Rectangle rectRight = new(drawX + singleWidth, drawY, singleWidth, singleHeight);

            e.Graphics.PageUnit = GraphicsUnit.Display;
            e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            e.Graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
            e.Graphics.CompositingQuality = System.Drawing.Drawing2D.CompositingQuality.HighQuality;

            // ✅ Không tạo bitmap ghép; vẽ 2 lần ảnh gốc -> ít RAM hơn rất nhiều
            e.Graphics.DrawImage(original, rectLeft);
            e.Graphics.DrawImage(original, rectRight);

            e.HasMorePages = false;
        };

        pd.PrintPage += handler;
        try
        {
            pd.Print();
        }
        finally
        {
            pd.PrintPage -= handler; // ✅ tháo event
        }
    }
}
