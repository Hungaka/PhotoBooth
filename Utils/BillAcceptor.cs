using System.IO.Ports;
using System.Management; // add reference System.Management
using System.Text;

namespace App_Photobooth.Utils
{
    public class BillAcceptor : IDisposable
    {
        // ====== Model config (tùy thiết bị) ======
        private const int MaxNoteCode = 72; // = maxValue trong code cũ
        private static readonly string[] SampleNoteValue =
        {
            "1000","2000","5000","10000","20000","50000","100000","200000","500000"
        };

        // ====== Serial ======
        private SerialPort? _port;
        private readonly List<byte> _rxBuffer = new();
        private readonly object _rxLock = new();

        // TX serialize
        private readonly SemaphoreSlim _txLock = new(1, 1);

        // State
        private volatile bool _enabled = false;
        private volatile bool _opened = false;

        // Events
        public event Action<int>? OnBillReceived;

        // ====== Public: tìm & nối cổng ======
        public string? FindProlificCOMPort()
        {
            using ManagementObjectSearcher searcher = new(
                "SELECT * FROM Win32_PnPEntity WHERE Name LIKE '%(COM%)'");

            foreach (ManagementBaseObject device in searcher.Get())
            {
                string name = device["Name"]?.ToString() ?? string.Empty;
                if (name.IndexOf("PL2303GT", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    name.IndexOf("Prolific", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    int start = name.LastIndexOf("(COM", StringComparison.Ordinal);
                    if (start >= 0)
                    {
                        int end = name.IndexOf(")", start, StringComparison.Ordinal);
                        if (end > start)
                        {
                            string comPort = name.Substring(start + 1, end - start - 1); // "COM15"
                            Console.WriteLine($"Tìm thấy cổng: {comPort}");
                            Connect(comPort);
                            return comPort;
                        }
                    }
                }
            }
            return null;
        }

        public bool Connect(string portName, int baudRate = 9600)
        {
            try
            {
                if (_opened) return true;

                _port = new SerialPort(portName, baudRate, Parity.None, 8, StopBits.One)
                {
                    Encoding = Encoding.ASCII,
                    ReadTimeout = 500,
                    WriteTimeout = 500
                };
                _port.DataReceived += OnDataReceived;
                _port.Open();

                _opened = true;
                Console.WriteLine($"Đã kết nối {portName}");
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Lỗi kết nối {portName}: {ex.Message}");
                _opened = false;
                _port = null;
                return false;
            }
        }

        public void Disconnect()
        {
            try
            {
                _enabled = false;
                if (_port != null)
                {
                    _port.DataReceived -= OnDataReceived;
                    if (_port.IsOpen) _port.Close();
                    _port.Dispose();
                    _port = null;
                }
                lock (_rxLock) _rxBuffer.Clear();
                _opened = false;
                Console.WriteLine("Đã ngắt kết nối.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Lỗi ngắt kết nối: {ex.Message}");
            }
        }

        public void Dispose() => Disconnect();

        // ====== Public command APIs ======

        /// <summary> Gửi lệnh hỏi trạng thái (ví dụ 0x0C). </summary>
        public Task GetStatusBillAsync() => WriteHexAsync("0C");

        public void GetStatusBill()
        {
            _ = GetStatusBillAsync();
        }

        /// <summary> Bật nhận tiền (idempotent). </summary>
        public Task EnableBillAsync()
        {
            Console.WriteLine($"Enable Bill Async: {_enabled}");
            if (_enabled) return Task.CompletedTask;
            _enabled = true;
            return WriteHexAsync("3E"); // lệnh enable của thiết bị
        }

        public void EnableBill() { _ = EnableBillAsync(); }

        /// <summary> Tắt nhận tiền (idempotent). </summary>
        private async Task DisableBillAsync()
        {
            try
            {
                System.Diagnostics.Debug.WriteLine("DisableBill: begin");
                // Ví dụ lệnh disable: thay "5E" bằng opcode thật của bạn
                await WriteHexAsync("5E");
                _enabled = false;
                System.Diagnostics.Debug.WriteLine("DisableBill: sent");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("DisableBill EX: " + ex);
                throw;
            }
        }

        public void DisableBill() { _ = DisableBillAsync(); }

        // ====== RX handler ======
        private void OnDataReceived(object? sender, SerialDataReceivedEventArgs e)
        {
            try
            {
                if (_port == null || !_port.IsOpen) return;

                int toRead = _port.BytesToRead;
                if (toRead <= 0) return;

                byte[] buf = new byte[toRead];
                int read = _port.Read(buf, 0, toRead);
                if (read <= 0) return;

                // Gom vào buffer chung
                lock (_rxLock)
                {
                    _rxBuffer.AddRange(buf.AsSpan(0, read).ToArray());
                }

                // Parse trong một try-catch riêng (không chặn thread nhận)
                _ = Task.Run(ProcessBufferSafe);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Lỗi DataReceived: {ex.Message}");
            }
        }

        private async Task ProcessBufferSafe()
        {
            try { await ProcessBufferAsync(); }
            catch (Exception ex)
            {
                Console.WriteLine($"Lỗi parse buffer: {ex.Message}");
                lock (_rxLock) _rxBuffer.Clear();
            }
        }

        /// <summary>
        /// Parse theo các mẫu bạn đã dùng:
        /// - [0]==0x80 && [1]==0x8F -> ACK "02"
        /// - [0]==0x81 && [1]==0x8F && [2] trong [0x40..MaxNoteCode] -> tính mệnh giá -> OnBillReceived -> ACK "02"
        /// Bất kỳ byte lẻ/không hợp lệ -> clear nhẹ tay để tránh treo.
        /// </summary>
        private async Task ProcessBufferAsync()
        {
            byte[] snapshot;
            lock (_rxLock)
            {
                snapshot = _rxBuffer.ToArray();
            }

            // Log ngắn gọn cho debug:
            Console.WriteLine("RX (" + snapshot.Length + "): " + BitConverter.ToString(snapshot).Replace("-", " "));

            // Giữ logic tương đương code cũ, nhưng cẩn thận null/length
            if (snapshot.Length == 0) return;

            // Một số thiết bị gửi 0x10 (DLE/keepalive), bỏ qua
            if (snapshot.Length == 1)
            {
                if (snapshot[0] == 0x10)
                {
                    ClearRx();
                    return;
                }
                if (snapshot[0] != 0x80 && snapshot[0] != 0x81)
                {
                    ClearRx();
                    return;
                }
            }

            if (snapshot.Length >= 2)
            {
                if (snapshot[0] == 0x80 && snapshot[1] == 0x8F)
                {
                    // ACK
                    await WriteHexAsync("02");
                    await Task.Delay(40);                  // NHỊP NGẮN cho thiết bị xử lý
                    await DisableBillAsync();              // luôn await để đảm bảo thực sự gửi
                    ClearRx();
                    return;
                }
                if (snapshot[0] != 0x80 && snapshot[0] != 0x81)
                {
                    ClearRx();
                    return;
                }
            }

            if (snapshot.Length >= 3)
            {
                if (snapshot[0] == 0x81 && snapshot[1] == 0x8F && snapshot[2] >= 0x40 && snapshot[2] <= MaxNoteCode)
                {
                    int index = (snapshot[2] % 60) - 4; // logic của bạn
                    if (index >= 0 && index < SampleNoteValue.Length)
                    {
                        if (int.TryParse(SampleNoteValue[index], out int billValue))
                        {
                            Console.WriteLine($"Credit: {billValue}");
                            OnBillReceived?.Invoke(billValue);
                        }
                    }
                    await WriteHexAsync("02"); // ACK
                    ClearRx();
                    return;
                }

                if (snapshot[0] != 0x80 && snapshot[0] != 0x81)
                {
                    ClearRx();
                    return;
                }
            }

            // Nếu buffer quá dài mà không parse được => clear để tránh kẹt
            if (snapshot.Length > 4)
            {
                ClearRx();
            }
        }

        private void ClearRx()
        {
            lock (_rxLock) _rxBuffer.Clear();
        }

        // ====== TX unified ======
        private async Task WriteHexAsync(string hexString, CancellationToken ct = default)
        {
            // Chuyển "02" / "5E" / "3E" / "0C" / "AA BB" -> bytes
            byte[] data;
            try
            {
                string cleaned = hexString.Replace(" ", "").Trim();
                if (cleaned.Length % 2 != 0)
                    throw new ArgumentException($"Hex không hợp lệ: {hexString}");

                data = Enumerable.Range(0, cleaned.Length / 2)
                                 .Select(i => Convert.ToByte(cleaned.Substring(i * 2, 2), 16))
                                 .ToArray();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Lỗi parse hex '{hexString}': {ex.Message}");
                return;
            }

            await WriteAsync(data, ct, label: hexString);
        }

        private async Task WriteAsync(byte[] data, CancellationToken ct = default, string? label = null)
        {
            if (_port == null || !_port.IsOpen)
            {
                Console.WriteLine("❌ Serial port chưa mở, bỏ qua TX.");
                return;
            }

            await _txLock.WaitAsync(ct);
            try
            {
                _port.Write(data, 0, data.Length);
                Console.WriteLine($"TX [{label ?? BitConverter.ToString(data)}]");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Lỗi TX: {ex.Message}");
            }
            finally
            {
                _txLock.Release();
            }
        }
    }
}
