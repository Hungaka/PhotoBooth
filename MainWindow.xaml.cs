using System.Windows;
using App_Photobooth.Forms;
using App_Photobooth.Utils;

namespace App_Photobooth
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {

        public MainWindow()
        {
            InitializeComponent();
            App_Photobooth.Utils.CleanupService.Start();
            FolderHelper.EnsureFoldersExist();
            MainFrame.Navigate(new Layouts());
            //MainFrame.Navigate(new Payment());
            //MainFrame.Navigate(new Frame());
            //MainFrame.Navigate(new Capture());
            //MainFrame.Navigate(new ChooseImages());
            //MainFrame.Navigate(new Filter());
            //MainFrame.Navigate(new Sticker());
            //MainFrame.Navigate(new Revenue());
            //MainFrame.Navigate(new PinEntry());
        }

    }
}