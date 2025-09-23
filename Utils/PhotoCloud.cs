using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using App_Photobooth.Database;

namespace App_Photobooth.Utils
{
    public class PhotoCloud
    {
        private string machineId = AppState.Instance.MachineId;
        public async Task<bool> UploadVideoToCloudAsync(string filePath, string sessionId)
        {
            try
            {
                if (!File.Exists(filePath))
                {
                    Console.WriteLine("Không tìm thấy file video: " + filePath);
                    SqliteHelper.DeleteFileItem(filePath);
                    return false;
                }

                using HttpClient client = new();
                using HttpRequestMessage request = new(HttpMethod.Post, "http://103.124.92.155:5043/api/upload/video");
                using MultipartFormDataContent content = new();

                content.Add(new StringContent(sessionId), "SessionID");
                content.Add(new StringContent(machineId), "MachineCode");

                FileStream stream = File.OpenRead(filePath);
                StreamContent streamContent = new(stream);
                streamContent.Headers.ContentType = new MediaTypeHeaderValue("video/mp4");
                content.Add(streamContent, "Video", Path.GetFileName(filePath));

                request.Content = content;

                HttpResponseMessage response = await client.SendAsync(request);

                if (!response.IsSuccessStatusCode)
                {
                    Console.WriteLine($"[Lỗi] Upload thất bại. Status: {(int)response.StatusCode} {response.ReasonPhrase}");
                    string errorDetails = await response.Content.ReadAsStringAsync();
                    Console.WriteLine("Chi tiết lỗi: " + errorDetails);
                    return false;
                }

                string result = await response.Content.ReadAsStringAsync();
                Console.WriteLine("[Thành công] " + result);
                return true;
            }
            catch (HttpRequestException ex)
            {
                Console.WriteLine("[Lỗi kết nối] Không thể kết nối đến server: " + ex.Message);
                return false;
            }
            catch (Exception ex)
            {
                Console.WriteLine("[Lỗi không xác định] " + ex.Message);
                return false;
            }
        }

        public async Task<bool> UploadImageToCloudAsync(string filePath, string sessionId)
        {
            try
            {
                if (!File.Exists(filePath))
                {
                    Console.WriteLine("Không tìm thấy file ảnh: " + filePath);
                    SqliteHelper.DeleteFileItem(filePath); // Xoá khỏi DB nếu không tìm thấy
                    return false;
                }

                using HttpClient client = new();
                using HttpRequestMessage request = new(HttpMethod.Post, "http://103.124.92.155:5043/api/upload/image");
                using MultipartFormDataContent content = new();

                content.Add(new StringContent(sessionId), "SessionID");
                content.Add(new StringContent(machineId), "MachineCode");

                using FileStream stream = File.OpenRead(filePath);
                StreamContent streamContent = new(stream);
                streamContent.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");

                content.Add(streamContent, "Image", Path.GetFileName(filePath));
                request.Content = content;

                HttpResponseMessage response = await client.SendAsync(request);

                if (!response.IsSuccessStatusCode)
                {
                    Console.WriteLine($"[Lỗi] Upload ảnh thất bại. Status: {(int)response.StatusCode} {response.ReasonPhrase}");
                    string errorDetails = await response.Content.ReadAsStringAsync();
                    Console.WriteLine("Chi tiết lỗi: " + errorDetails);
                    return false;
                }

                string result = await response.Content.ReadAsStringAsync();
                Console.WriteLine("[Thành công] " + result);
                return true;
            }
            catch (HttpRequestException ex)
            {
                Console.WriteLine("[Lỗi kết nối] Không thể kết nối đến server: " + ex.Message);
                return false;
            }
            catch (Exception ex)
            {
                Console.WriteLine("[Lỗi không xác định] " + ex.Message);
                return false;
            }
        }

        public void StartUploadMissingFiles()
        {
            Task.Run(async () =>
            {
                List<Models.FileItem> items = SqliteHelper.GetPendingUploads();

                foreach (Models.FileItem item in items)
                {
                    bool success = false;

                    if (item.FileType == "image")
                    {
                        success = await UploadImageToCloudAsync(item.FileName, item.SessionId);
                    }
                    else if (item.FileType == "video")
                    {
                        success = await UploadVideoToCloudAsync(item.FileName, item.SessionId);
                    }

                    if (success)
                    {
                        SqliteHelper.UpdateFileItemUploadStatus(item.FileName, true);
                        Console.WriteLine($"[✔] Đã upload: {item.FileName}");
                    }
                    else
                    {
                        Console.WriteLine($"[✘] Upload thất bại: {item.FileName}");
                    }
                }
            });
        }
    }
}
