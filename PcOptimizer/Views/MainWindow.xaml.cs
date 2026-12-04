using System.ComponentModel;
using System.Windows;
using PcOptimizer.Helpers;
using PcOptimizer.ViewModels;
using Wpf.Ui.Controls;

namespace PcOptimizer.Views;

public partial class MainWindow : FluentWindow
{
    private readonly MainWindowViewModel _viewModel;
    private readonly FluidSpring _navPillSpring;
    private bool _navInitialized;

    public MainWindow()
    {
        InitializeComponent();

        _viewModel = new MainWindowViewModel();
        DataContext = _viewModel;

        // Critically-damped Apple spring (damping 1.0, response 0.30s) for the sliding nav pill.
        // Interruptible at any moment: rapid clicks redirect seamlessly from live presentation Y.
        _navPillSpring = new FluidSpring(
            initialValue: 0,
            onUpdate: y => NavPillTransform.Y = y,
            dampingRatio: 1.0,
            response: 0.30);

        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        Loaded += OnWindowLoaded;
        StateChanged += OnWindowStateChanged;
        Closed += (_, _) => _navPillSpring.Stop();
    }

    private void OnWindowStateChanged(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Maximized)
        {
            WindowState = WindowState.Normal;
        }
    }

    private void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        UpdateActiveNavIndicator(_viewModel.ActivePageKey, animate: false);
        _navInitialized = true;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainWindowViewModel.ActivePageKey))
        {
            UpdateActiveNavIndicator(_viewModel.ActivePageKey, animate: _navInitialized);
        }
        else if (e.PropertyName == nameof(MainWindowViewModel.CurrentView))
        {
            FluidMotion.MaterializeElement(PageContentHost, verticalOffset: 10.0);
        }
    }

    private void UpdateActiveNavIndicator(string activeKey, bool animate)
    {
        FrameworkElement? activeButton = null;

        foreach (var child in NavButtonsPanel.Children)
        {
            if (child is Button btn)
            {
                bool isMatch = string.Equals(
                    btn.CommandParameter?.ToString(),
                    activeKey,
                    StringComparison.OrdinalIgnoreCase);

                btn.Tag = isMatch ? "Active" : null;
                if (isMatch)
                    activeButton = btn;
            }
        }

        if (activeButton is null)
            return;

        // Ensure layout is measured before reading relative coordinates
        NavHost.UpdateLayout();
        var topLeft = activeButton.TranslatePoint(new Point(0, 0), NavHost);

        if (animate)
            _navPillSpring.AnimateTo(topLeft.Y);
        else
            _navPillSpring.SnapTo(topLeft.Y);
    }
}
