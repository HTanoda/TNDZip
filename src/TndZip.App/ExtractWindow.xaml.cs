using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using TndZip.Core.Ui;

namespace TndZip.App;

public partial class ExtractWindow : Window
{
    readonly ExtractViewModel vm;
    bool closeWhenIdle;

    public ExtractWindow(ExtractViewModel vm)
    {
        this.vm = vm;
        InitializeComponent();
        DataContext = vm;
        vm.PropertyChanged += OnViewModelChanged;
    }

    void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ExtractViewModel.Stage)) return;
        if (closeWhenIdle && vm.Stage != ExtractStage.Working)
        {
            closeWhenIdle = false;
            // Finished before the cancel took effect: show the result instead of closing.
            if (vm.Stage != ExtractStage.Done) Dispatcher.BeginInvoke(Close);
            return;
        }
        // Keyboard focus moves only into a window the user is already in; an inactive window is never activated from here.
        if (vm.Stage == ExtractStage.NeedPassword && IsActive)
            Dispatcher.BeginInvoke(() => PasswordInput.Focus());
    }

    void OnPasswordChanged(object sender, RoutedEventArgs e) => vm.Password = PasswordInput.Password;

    void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        if (vm.Stage == ExtractStage.Working) vm.CancelCommand.Execute(null);
        else Close();
    }

    // Closing while the job runs: cancel it, wait for it to finish, then close.
    void OnClosing(object? sender, CancelEventArgs e)
    {
        if (vm.Stage is not (ExtractStage.Working or ExtractStage.Probing)) return;
        e.Cancel = true;
        closeWhenIdle = true;
        vm.CancelCommand.Execute(null);
    }

    void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
