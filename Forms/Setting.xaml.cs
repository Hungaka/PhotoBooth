using App_Photobooth.Utils;
using System.Windows;
using System.Windows.Controls;

namespace App_Photobooth.Forms
{
    public partial class Setting : Page
    {
        private List<CameraInfoLite> _cachedCams = new();

        public Setting()
        {
            InitializeComponent();
            LoadSettingData();
        }

        // ==== Model cho Combo ====
        public sealed class CameraInfoLite
        {
            public int Index { get; init; }
            public string Label { get; init; } = "";   // ví dụ: "Camera #1"
            public override string ToString() => Label;
        }


        // ==== Tải / lưu các setting khác ====
        private void LoadSettingData()
        {
            Price2x6FirstTextBox.Text = AppState.Instance.Price2x6First.ToString();
            Price2x6ExtraTextBox.Text = AppState.Instance.Price2x6Extra.ToString();
            Price4x6FirstTextBox.Text = AppState.Instance.Price4x6First.ToString();
            Price4x6ExtraTextBox.Text = AppState.Instance.Price4x6Extra.ToString();
            FirstShotDelayTextBox.Text = AppState.Instance.FirstShotDelay.ToString();
            OtherShotDelayTextBox.Text = AppState.Instance.OtherShotDelay.ToString();
            PinCodeTextBox.Text = AppState.Instance.PinCode;
            ScalePercentTextBox.Text = AppState.Instance.ScalePercent.ToString();
            OffsetXTextBox.Text = AppState.Instance.OffsetX.ToString();
            OffsetYTextBox.Text = AppState.Instance.OffsetY.ToString();
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            AppState.Instance.Price2x6First = ParseIntOr(Price2x6FirstTextBox.Text, AppState.Instance.Price2x6First);
            AppState.Instance.Price2x6Extra = ParseIntOr(Price2x6ExtraTextBox.Text, AppState.Instance.Price2x6Extra);
            AppState.Instance.Price4x6First = ParseIntOr(Price4x6FirstTextBox.Text, AppState.Instance.Price4x6First);
            AppState.Instance.Price4x6Extra = ParseIntOr(Price4x6ExtraTextBox.Text, AppState.Instance.Price4x6Extra);
            AppState.Instance.FirstShotDelay = ParseIntOr(FirstShotDelayTextBox.Text, AppState.Instance.FirstShotDelay);
            AppState.Instance.OtherShotDelay = ParseIntOr(OtherShotDelayTextBox.Text, AppState.Instance.OtherShotDelay);
            AppState.Instance.PinCode = PinCodeTextBox.Text ?? AppState.Instance.PinCode;
            AppState.Instance.ScalePercent = ParseIntOr(ScalePercentTextBox.Text, AppState.Instance.ScalePercent);
            AppState.Instance.OffsetX = ParseIntOr(OffsetXTextBox.Text, AppState.Instance.OffsetX);
            AppState.Instance.OffsetY = ParseIntOr(OffsetYTextBox.Text, AppState.Instance.OffsetY);


            FolderHelper.SaveAppStateToJson();
            MessageBox.Show("Cài đặt đã được lưu!", "Thông báo", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private static int ParseIntOr(string? s, int fallback)
            => int.TryParse(s, out int v) ? v : fallback;

        private void TextBox_GotFocus(object sender, RoutedEventArgs e)
        {
            KeyboardHelper.ShowTouchKeyboard();
        }

        private void BackButton_Click(object sender, RoutedEventArgs e) => NavigationService?.GoBack();
        private void ExitButton_Click(object sender, RoutedEventArgs e) => Application.Current.Shutdown();

    }
}
