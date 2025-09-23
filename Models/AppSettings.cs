namespace App_Photobooth.Models
{
    public class AppSettings
    {
        public int Price2x6First { get; set; }
        public int Price2x6Extra { get; set; }
        public int Price4x6First { get; set; }
        public int Price4x6Extra { get; set; }
        public int FirstShotDelay { get; set; }
        public int OtherShotDelay { get; set; }
        public string PinCode { get; set; } // Default PIN code
        public int ScalePercent { get; set; } // Default scale percent
        public int offsetX { get; set; } // Default X offset
        public int offsetY { get; set; } // Default Y offset

    }
}
