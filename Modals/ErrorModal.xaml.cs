using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media; // 👈 cần cho VisualTreeHelper

namespace App_Photobooth.Modals
{
    public enum ModalResult { Primary, Secondary, Tertiary, Closed }

    public partial class ErrorModal : UserControl
    {
        private Action? _onPrimary, _onSecondary, _onTertiary;
        private TaskCompletionSource<ModalResult>? _tcs;

        // ===== Single-instance per Window =====
        private static readonly object _lock = new();
        private static WeakReference<ErrorModal>? _current; // giữ tham chiếu modal đang mở (ở window gần nhất)

        public ErrorModal()
        {
            InitializeComponent();
            Loaded += (_, __) => Keyboard.Focus(BtnPrimary);

            BtnPrimary.Click += (s, e) => CloseWith(ModalResult.Primary, _onPrimary);
            BtnSecondary.Click += (s, e) => CloseWith(ModalResult.Secondary, _onSecondary);
            BtnTertiary.Click += (s, e) => CloseWith(ModalResult.Tertiary, _onTertiary);

            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) { CloseWith(ModalResult.Closed, null); e.Handled = true; }
                else if (e.Key == Key.Enter) { CloseWith(ModalResult.Primary, _onPrimary); e.Handled = true; }
            };
        }

        private void CloseWith(ModalResult res, Action? cb)
        {
            // tháo khỏi UI
            RemoveFromParent(this);

            // callback sync
            try { cb?.Invoke(); } catch { /* swallow */ }

            // callback async
            _tcs?.TrySetResult(res);

            // clear singleton nếu chính là modal đang giữ tham chiếu
            lock (_lock)
            {
                if (_current != null && _current.TryGetTarget(out var m) && ReferenceEquals(m, this))
                    _current = null;
            }
        }

        private static void AttachTo(Window win, ErrorModal modal)
        {
            // Trước khi gắn, đảm bảo không còn modal cũ:
            RemoveExistingModals(win);

            // Nếu content là Panel: add thẳng
            if (win.Content is Panel panel)
            {
                panel.Children.Add(modal);
                Panel.SetZIndex(modal, int.MaxValue);
            }
            // Nếu content là UIElement đơn: wrap vào Grid
            else if (win.Content is UIElement ui)
            {
                var grid = new Grid();
                win.Content = null;
                grid.Children.Add(ui);
                win.Content = grid;
                grid.Children.Add(modal);
                Panel.SetZIndex(modal, int.MaxValue);
            }
            // Trường hợp khác: đặt tạm vào ContentPresenter
            else
            {
                win.Content = new ContentPresenter { Content = modal };
            }

            lock (_lock) { _current = new WeakReference<ErrorModal>(modal); }
        }

        /// <summary>Gỡ tất cả ErrorModal hiện có trong Window (nếu có).</summary>
        private static void RemoveExistingModals(Window win)
        {
            // 1) Nếu đang giữ tham chiếu modal trước đó, gỡ nó trước
            lock (_lock)
            {
                if (_current != null && _current.TryGetTarget(out var old))
                {
                    RemoveFromParent(old);
                    _current = null;
                }
            }

            // 2) Quét visual tree để chắc chắn không còn sót
            if (win?.Content is DependencyObject root)
                RemoveAllInTree<ErrorModal>(root);
        }

        /// <summary>Gỡ control khỏi parent của nó (Panel/ContentPresenter).</summary>
        private static void RemoveFromParent(ErrorModal modal)
        {
            if (modal.Parent is Panel p) p.Children.Remove(modal);
            else if (modal.Parent is ContentPresenter cp) cp.Content = null;
        }

        /// <summary>Loại bỏ mọi control kiểu T trong cây visual.</summary>
        private static void RemoveAllInTree<T>(DependencyObject root) where T : UIElement
        {
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is Panel panel)
                {
                    // remove all T in this panel
                    for (int j = panel.Children.Count - 1; j >= 0; j--)
                        if (panel.Children[j] is T t) panel.Children.Remove(t);
                }
                else if (child is ContentPresenter cp && cp.Content is T)
                {
                    cp.Content = null;
                }

                // recurse
                RemoveAllInTree<T>(child);
            }
        }

        // ====== API ======

        public static void Show(
            Window owner,
            string title,
            string message,
            string? details = null,
            string primaryText = "OK", Action? onPrimary = null,
            string? secondaryText = null, Action? onSecondary = null,
            string? tertiaryText = null, Action? onTertiary = null)
        {
            var modal = new ErrorModal();
            modal.TitleText.Text = title;
            modal.MessageText.Text = message;

            if (string.IsNullOrWhiteSpace(details))
                modal.DetailsExpander.Visibility = Visibility.Collapsed;
            else
            {
                modal.DetailsExpander.Visibility = Visibility.Visible;
                modal.DetailsText.Text = details;
            }

            modal.BtnPrimary.Content = string.IsNullOrWhiteSpace(primaryText) ? "OK" : primaryText;
            modal._onPrimary = onPrimary;

            if (!string.IsNullOrWhiteSpace(secondaryText))
            {
                modal.BtnSecondary.Content = secondaryText;
                modal.BtnSecondary.Visibility = Visibility.Visible;
                modal._onSecondary = onSecondary;
            }

            if (!string.IsNullOrWhiteSpace(tertiaryText))
            {
                modal.BtnTertiary.Content = tertiaryText;
                modal.BtnTertiary.Visibility = Visibility.Visible;
                modal._onTertiary = onTertiary;
            }

            if (owner.Dispatcher.CheckAccess()) AttachTo(owner, modal);
            else owner.Dispatcher.Invoke(() => AttachTo(owner, modal));
        }

        public static Task<ModalResult> ShowAsync(
            Window owner,
            string title,
            string message,
            string? details = null,
            string primaryText = "OK",
            string? secondaryText = null,
            string? tertiaryText = null)
        {
            var modal = new ErrorModal();
            modal._tcs = new TaskCompletionSource<ModalResult>();

            modal.TitleText.Text = title;
            modal.MessageText.Text = message;

            if (string.IsNullOrWhiteSpace(details))
                modal.DetailsExpander.Visibility = Visibility.Collapsed;
            else
            {
                modal.DetailsExpander.Visibility = Visibility.Visible;
                modal.DetailsText.Text = details;
            }

            modal.BtnPrimary.Content = string.IsNullOrWhiteSpace(primaryText) ? "OK" : primaryText;

            if (!string.IsNullOrWhiteSpace(secondaryText))
            {
                modal.BtnSecondary.Content = secondaryText;
                modal.BtnSecondary.Visibility = Visibility.Visible;
            }

            if (!string.IsNullOrWhiteSpace(tertiaryText))
            {
                modal.BtnTertiary.Content = tertiaryText;
                modal.BtnTertiary.Visibility = Visibility.Visible;
            }

            if (owner.Dispatcher.CheckAccess()) AttachTo(owner, modal);
            else owner.Dispatcher.Invoke(() => AttachTo(owner, modal));

            return modal._tcs.Task;
        }
    }
}
