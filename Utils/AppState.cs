using System.Diagnostics;
using System.Runtime;
using System.Runtime.InteropServices;

namespace App_Photobooth.Utils
{
    public class AppState
    {
        private static readonly Lazy<AppState> _instance = new(() => new AppState());
        public static AppState Instance => _instance.Value;

        // ================== SESSION DATA ==================
        public string SessionId { get; private set; }
        public string MachineId { get; private set; }
        public List<string> SelectedPhotoPaths { get; private set; } = new();
        public string SelectedFramePath { get; private set; }
        public int selectCamera { get; set; }
        public string Layout { get; private set; }
        public bool Landscape { get; set; } = false;
        public int countdownFirstPhotoValue { get; private set; }
        public int countdownExtraPhotoValue { get; private set; }

        public string finalImagePath { get; private set; }

        public string finalVideoPath { get; set; }
        public int CurrentCameraIndex { get; set; } = 0;

        public int TotalAmount { get; set; } = 0;

        public int TotalPhotos { get; set; } = 0;

        public int Price2x6First { get; set; }

        public int Price2x6Extra { get; set; }

        public int Price4x6First { get; set; }

        public int Price4x6Extra { get; set; }

        public int FirstShotDelay { get; set; }

        public int OtherShotDelay { get; set; }

        public string PinCode { get; set; } // Default PIN code
        public int ScalePercent { get; set; } // Default scale percent
        public int OffsetX { get; set; } // Default X offset
        public int OffsetY { get; set; } // Default Y offset

        public int LowAngleIndex { get; set; } = 0;
        public int HighAngleIndex { get; set; } = 1;


        // =============== CHANGE NOTIFICATION ===============
        public event Action<string, object> OnSessionChanged;

        // =============== MUTATION METHODS ==================
        public void SetSessionId(string sessionId)
        {
            SessionId = sessionId;
            OnSessionChanged?.Invoke(nameof(SessionId), sessionId);
        }

        public void SetMachineId(string machineId)
        {
            MachineId = machineId;
            OnSessionChanged?.Invoke(nameof(MachineId), machineId);
        }

        public void SetPhotoPaths(List<string> paths)
        {
            SelectedPhotoPaths = paths;
            OnSessionChanged?.Invoke(nameof(SelectedPhotoPaths), paths);
        }

        public void AddPhoto(string path)
        {
            SelectedPhotoPaths.Add(path);
            OnSessionChanged?.Invoke(nameof(SelectedPhotoPaths), SelectedPhotoPaths);
        }

        public void SetFramePath(string framePath)
        {
            SelectedFramePath = framePath;
            OnSessionChanged?.Invoke(nameof(SelectedFramePath), framePath);
        }

        public void SetLayout(string layout)
        {
            Layout = layout;
            OnSessionChanged?.Invoke(nameof(Layout), layout);
        }

        public void SetCountdownFirstValue(int value)
        {
            countdownFirstPhotoValue = value;
            OnSessionChanged?.Invoke(nameof(countdownFirstPhotoValue), value);
        }

        public void SetCountdownExtraValue(int value)
        {
            countdownExtraPhotoValue = value;
            OnSessionChanged?.Invoke(nameof(countdownExtraPhotoValue), value);
        }

        public void SetFinalImagePath(string path)
        {
            finalImagePath = path;
            OnSessionChanged?.Invoke(nameof(finalImagePath), path);
        }

        // ================== RESET ==================
        public void Reset(bool compactLoh = true, bool trimWorkingSet = true, bool dropEventSubscribers = false)
        {
            // CẮT THAM CHIẾU – quan trọng để GC gom được
            SessionId = null;
            finalImagePath = null;
            finalVideoPath = null;
            SelectedFramePath = null;
            Layout = null;

            // Dọn list + trả lại bộ nhớ nền
            if (SelectedPhotoPaths != null)
            {
                SelectedPhotoPaths.Clear();
                SelectedPhotoPaths.TrimExcess();
            }

            // Reset các flag/giá trị phiên
            TotalAmount = 0;
            TotalPhotos = 0;
            countdownFirstPhotoValue = 0;
            countdownExtraPhotoValue = 0;

            // (tuỳ chọn) xoá toàn bộ subscribers để tránh giữ tham chiếu không cần thiết
            if (dropEventSubscribers)
            {
                OnSessionChanged = null;
            }
            else
            {
                OnSessionChanged?.Invoke("Reset", null);
            }

            // ==== Tối ưu bộ nhớ: chỉ làm ở ranh giới phiên ====
            if (compactLoh)
            {
                try
                {
                    GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
                    GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
                }
                catch { /* ignore */ }
            }

            if (trimWorkingSet)
            {
                try { MemoryTrimmer.TrimProcessWorkingSet(); } catch { /* ignore */ }
            }
        }
    }

    internal static class MemoryTrimmer
    {
        // Win32: yêu cầu OS cắt Working Set (RAM hiển thị) xuống
        [DllImport("kernel32.dll")]
        private static extern bool SetProcessWorkingSetSize(IntPtr hProcess, int dwMinimumWorkingSetSize, int dwMaximumWorkingSetSize);

        public static void TrimProcessWorkingSet()
        {
            using Process proc = Process.GetCurrentProcess();
            // -1,-1 = để OS tự tính; gọi sau GC giúp Working Set giảm mạnh
            SetProcessWorkingSetSize(proc.Handle, -1, -1);
        }
    }
}

