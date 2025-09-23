using System.Runtime.InteropServices;
using System.Windows;
using App_Photobooth.Database;
using App_Photobooth.Utils;

namespace App_Photobooth
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        public static BillAcceptor BillAcceptorInstance = new();
        public static PhotoCloud PhotoCloudInstance = new();
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool AllocConsole();
        protected override void OnStartup(StartupEventArgs e)
        {
            AllocConsole(); // ✅ mở console khi khởi động
            base.OnStartup(e);
            SqliteHelper.EnsureTablesExist("Data Source=store.db");
            string machineId = InforMachine.GetMachineId();
            Console.WriteLine("Mã máy photobooth: " + machineId);
            AppState.Instance.SetMachineId(machineId);
            BillAcceptorInstance.FindProlificCOMPort();
            PhotoCloudInstance.StartUploadMissingFiles();
              
        }
    }

}
