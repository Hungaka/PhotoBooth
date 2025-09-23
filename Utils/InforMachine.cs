using System.Management;
using System.Security.Cryptography;
using System.Text;

namespace App_Photobooth.Utils
{
    internal class InforMachine
    {
        /// <summary>
        /// Lấy mã máy duy nhất (unique, ổn định giữa các lần khởi động).
        /// </summary>
        /// <returns>Chuỗi mã máy đã mã hoá SHA256 (viết hoa, không dấu gạch)</returns>
        public static string GetMachineId()
        {
            string boardSerial = GetWMIProperty("Win32_BaseBoard", "SerialNumber");
            string cpuId = GetWMIProperty("Win32_Processor", "ProcessorId");
            string volumeSerial = GetVolumeSerial("C");

            string rawId = $"{boardSerial}-{cpuId}-{volumeSerial}";
            string fullHash = ComputeSHA256(rawId);

            // Trả về 6 ký tự cuối làm mã định danh
            return fullHash.Substring(fullHash.Length - 6);
        }


        private static string GetWMIProperty(string wmiClass, string property)
        {
            try
            {
                using ManagementObjectSearcher searcher = new($"SELECT {property} FROM {wmiClass}");
                foreach (ManagementObject obj in searcher.Get())
                {
                    return obj[property]?.ToString()?.Trim() ?? "";
                }
            }
            catch { }
            return "";
        }

        private static string GetVolumeSerial(string driveLetter)
        {
            try
            {
                using ManagementObject mo = new($@"win32_logicaldisk.deviceid=""{driveLetter}:""");
                mo.Get();
                return mo["VolumeSerialNumber"]?.ToString() ?? "";
            }
            catch { return ""; }
        }

        private static string ComputeSHA256(string input)
        {
            using SHA256 sha = SHA256.Create();
            byte[] bytes = Encoding.UTF8.GetBytes(input);
            byte[] hash = sha.ComputeHash(bytes);
            return BitConverter.ToString(hash).Replace("-", "").ToUpperInvariant();
        }
    }
}
