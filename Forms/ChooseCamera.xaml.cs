using System.Windows;
using System.Windows.Controls;
using App_Photobooth.Utils;

namespace App_Photobooth.Forms
{
    /// <summary>
    /// Interaction logic for ChooseCamera.xaml
    /// </summary>
    public partial class ChooseCamera : Page
    {
        public ChooseCamera()
        {
            InitializeComponent();
        }

        private void ChooseCamGocNgang_Click(object sender, RoutedEventArgs e)
        {
            AppState.Instance.selectCamera = 0;
            this.NavigationService?.Navigate(new Capture());

        }

        private void ChooseCamGocCao_Click(object sender, RoutedEventArgs e)
        {
            AppState.Instance.selectCamera = 1;
            this.NavigationService?.Navigate(new Capture());
        }
    }
}
