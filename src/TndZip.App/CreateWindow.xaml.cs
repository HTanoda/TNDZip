using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using TndZip.Core.Passwords;
using TndZip.Core.Ui;

namespace TndZip.App;

public partial class CreateWindow : Window
{
    readonly CreateViewModel vm;
    bool syncing;
    bool closeWhenIdle;
    PasswordStrength announcedStrength;
    const double InputWidth = 956, ResultWidth = 560; // 956 leaves about 940 inside the window's frame

    public CreateWindow(CreateViewModel vm)
    {
        this.vm = vm;
        InitializeComponent();
        // Never taller than the work area: the middle of the Input stage scrolls instead. The check harness sets its own value after construction.
        MaxHeight = SystemParameters.WorkArea.Height;
        // The design says the password is typed in plain sight by default; "隠す" masks it.
        vm.PasswordVisible = true;
        DataContext = vm;
        vm.PropertyChanged += OnViewModelChanged;
        // The theme's TextBox shows its own clear button at the right edge while it has the focus, which is where the eye button sits.
        PasswordText.Loaded += (_, _) =>
        {
            PasswordText.ApplyTemplate();
            if (PasswordText.Template?.FindName("DeleteButton", PasswordText) is UIElement clear) clear.Visibility = Visibility.Collapsed;
        };
    }

    // The visible TextBox is bound to the view model; the PasswordBox cannot be bound, so the two are kept equal here.
    void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CreateViewModel.Password) && PasswordMasked.Password != vm.Password)
        {
            syncing = true;
            PasswordMasked.Password = vm.Password;
            syncing = false;
        }
        else if (e.PropertyName == nameof(CreateViewModel.Strength))
        {
            // Read out the strength when it changes, not on every key; posted so the text on screen is already the new one.
            if (vm.Strength != announcedStrength) Dispatcher.BeginInvoke(() => Announce(StrengthText));
            announcedStrength = vm.Strength;
        }
        else if (e.PropertyName == nameof(CreateViewModel.Stage))
        {
            DropOverlay.Visibility = Visibility.Collapsed;
            // The input screen is two columns wide (the Width in the XAML); working and the results are one column, so the window narrows around its center.
            var width = vm.Stage == CreateStage.Input ? InputWidth : ResultWidth;
            if (width != Width)
            {
                Left += (Width - width) / 2;
                Width = width;
            }
            if (closeWhenIdle && vm.Stage != CreateStage.Working)
            {
                closeWhenIdle = false;
                // The job finished before the cancel took effect: keep the window so the user sees the result and the password.
                if (vm.Stage != CreateStage.Done) Dispatcher.BeginInvoke(Close);
            }
            // Keyboard focus moves only into a window the user is already in; an inactive window is never activated from here.
            if (vm.Stage == CreateStage.Done && IsActive) Dispatcher.BeginInvoke(() => CopyPasswordButton.Focus());
        }
    }

    // Tells a screen reader that a live region (AutomationProperties.LiveSetting) changed. No peer means no screen reader is listening.
    static void Announce(UIElement element) =>
        UIElementAutomationPeer.FromElement(element)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);

    void OnCopyPassword(object sender, RoutedEventArgs e)
    {
        vm.CopyPasswordCommand.Execute(null);
        ShowCopied((Button)sender);
    }

    void OnCopyGuide(object sender, RoutedEventArgs e)
    {
        vm.CopyGuideCommand.Execute(null);
        ShowCopied((Button)sender);
    }

    // Reached only when the copy did not throw. The pressed button says so for 2 seconds; its width is pinned so nothing moves.
    async void ShowCopied(Button button)
    {
        if (button.Tag is not null) return; // already saying it
        var content = button.Content;
        var name = AutomationProperties.GetName(button);
        button.Tag = content;
        button.MinWidth = Math.Max(button.MinWidth, button.ActualWidth);
        var text = new TextBlock();
        text.Inlines.Add(new Run("") { FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 12, BaselineAlignment = BaselineAlignment.Center });
        text.Inlines.Add(new Run(" コピーしました"));
        button.Content = text;
        AutomationProperties.SetName(button, "コピーしました");
        Announce(button);
        await Task.Delay(2000);
        button.Content = content;
        AutomationProperties.SetName(button, name);
        button.Tag = null;
    }

    void OnPasswordBoxChanged(object sender, RoutedEventArgs e)
    {
        if (!syncing) vm.Password = PasswordMasked.Password;
    }

    void OnPreviewDragOver(object sender, DragEventArgs e)
    {
        var files = e.Data.GetDataPresent(DataFormats.FileDrop);
        e.Effects = files ? DragDropEffects.Copy : DragDropEffects.None;
        // The overlay is inside the Input stage, so it only shows there.
        DropOverlay.Visibility = files ? Visibility.Visible : Visibility.Collapsed;
        e.Handled = true;
    }

    // Also raised when the pointer moves from one child to the next: only leaving the window hides the overlay.
    void OnPreviewDragLeave(object sender, DragEventArgs e)
    {
        var p = e.GetPosition(this);
        if (p.X <= 0 || p.Y <= 0 || p.X >= ActualWidth || p.Y >= ActualHeight) DropOverlay.Visibility = Visibility.Collapsed;
    }

    void OnPreviewDrop(object sender, DragEventArgs e)
    {
        DropOverlay.Visibility = Visibility.Collapsed;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths) vm.AddPaths(paths);
        e.Handled = true;
    }

    void OnItemListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Delete) return;
        foreach (var item in ItemList.SelectedItems.OfType<InputItem>().ToList()) vm.RemoveItemCommand.Execute(item);
        e.Handled = true;
    }

    // Esc: cancel while working, otherwise close.
    void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        if (vm.Stage == CreateStage.Working) vm.CancelCommand.Execute(null);
        else Close();
    }

    // Closing while the job runs: cancel it, wait for it to finish (so no 7z is left writing), then close.
    void OnClosing(object? sender, CancelEventArgs e)
    {
        if (vm.Stage != CreateStage.Working) return;
        e.Cancel = true;
        closeWhenIdle = true;
        vm.CancelCommand.Execute(null);
    }

    void OnTogglePasswordVisible(object sender, RoutedEventArgs e) => vm.PasswordVisible = !vm.PasswordVisible;

    void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    void OnAbout(object sender, RoutedEventArgs e) => new AboutWindow { Owner = this }.ShowDialog();
}
