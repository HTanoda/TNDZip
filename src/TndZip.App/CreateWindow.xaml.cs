using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using TndZip.Core.Ui;

namespace TndZip.App;

public partial class CreateWindow : Window
{
    readonly CreateViewModel vm;
    bool syncing;
    bool closeWhenIdle;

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
        else if (e.PropertyName == nameof(CreateViewModel.Stage) && closeWhenIdle && vm.Stage != CreateStage.Working)
        {
            closeWhenIdle = false;
            // The job finished before the cancel took effect: keep the window so the user sees the result and the password.
            if (vm.Stage != CreateStage.Done) Dispatcher.BeginInvoke(Close);
        }
    }

    void OnPasswordBoxChanged(object sender, RoutedEventArgs e)
    {
        if (!syncing) vm.Password = PasswordMasked.Password;
    }

    void OnPreviewDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    void OnPreviewDrop(object sender, DragEventArgs e)
    {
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
