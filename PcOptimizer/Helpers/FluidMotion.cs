using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace PcOptimizer.Helpers;

/// <summary>
/// Interruptible, velocity-preserving spring integrator using Apple's
/// (dampingRatio, response) parameterization synchronized to WPF's display clock
/// (CompositionTarget.Rendering).
/// </summary>
public sealed class FluidSpring
{
    private readonly Action<double> _onUpdate;
    private readonly Action? _onSettled;
    private readonly double _dampingRatio;
    private readonly double _response;

    private double _value;
    private double _target;
    private double _velocity;
    private bool _isRunning;
    private long _lastTimestamp;

    public double Value => _value;
    public double Target => _target;
    public double Velocity => _velocity;

    /// <param name="initialValue">Starting presentation value.</param>
    /// <param name="dampingRatio">1.0 = critically damped (Apple default, no overshoot). &lt; 1.0 = subtle bounce.</param>
    /// <param name="response">Approximate response time in seconds (Apple default: 0.3–0.4s).</param>
    public FluidSpring(
        double initialValue,
        Action<double> onUpdate,
        double dampingRatio = 1.0,
        double response = 0.32,
        Action? onSettled = null)
    {
        _value = initialValue;
        _target = initialValue;
        _onUpdate = onUpdate;
        _dampingRatio = Math.Clamp(dampingRatio, 0.2, 2.0);
        _response = Math.Max(0.05, response);
        _onSettled = onSettled;
    }

    public static bool IsReducedMotionEnabled => !SystemParameters.ClientAreaAnimation;

    /// <summary>
    /// Immediately snaps to a value without animation (e.g. initial layout).
    /// </summary>
    public void SnapTo(double value)
    {
        Stop();
        _value = value;
        _target = value;
        _velocity = 0;
        _onUpdate(_value);
    }

    /// <summary>
    /// Retargets the spring from its current live presentation value while
    /// preserving velocity — never jumping or hitting a "brick wall".
    /// </summary>
    public void AnimateTo(double target, double? initialVelocity = null)
    {
        _target = target;

        if (initialVelocity.HasValue)
            _velocity = initialVelocity.Value;

        if (IsReducedMotionEnabled)
        {
            SnapTo(target);
            _onSettled?.Invoke();
            return;
        }

        if (!_isRunning)
        {
            _isRunning = true;
            _lastTimestamp = Stopwatch.GetTimestamp();
            CompositionTarget.Rendering += OnRendering;
        }
    }

    public void Stop()
    {
        if (_isRunning)
        {
            _isRunning = false;
            CompositionTarget.Rendering -= OnRendering;
        }
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        long now = Stopwatch.GetTimestamp();
        double dt = (now - _lastTimestamp) / (double)Stopwatch.Frequency;
        _lastTimestamp = now;

        // Clamp dt to prevent instability after window drag or frame hitch
        if (dt <= 0) return;
        if (dt > 0.05) dt = 0.05;

        // Convert Apple (dampingRatio, response) to angular frequency & damping
        double omega = 2.0 * Math.PI / _response;
        double stiffness = omega * omega;
        double damping = 2.0 * _dampingRatio * omega;

        // Sub-step twice for high numerical stability on fast springs
        const int subSteps = 2;
        double h = dt / subSteps;
        for (int i = 0; i < subSteps; i++)
        {
            double displacement = _value - _target;
            double acceleration = -stiffness * displacement - damping * _velocity;
            _velocity += acceleration * h;
            _value += _velocity * h;
        }

        if (Math.Abs(_value - _target) < 0.001 && Math.Abs(_velocity) < 0.001)
        {
            _value = _target;
            _velocity = 0;
            _onUpdate(_value);
            Stop();
            _onSettled?.Invoke();
            return;
        }

        _onUpdate(_value);
    }
}

/// <summary>
/// Attached behaviors bringing Apple's Fluid Interface principles to WPF controls:
/// - Instant pointer-down tactile press scale (0.97) with interruptible spring release
/// - Fluid, non-blocking page transitions that respect Windows reduced-motion settings
/// </summary>
public static class FluidMotion
{
    public static readonly DependencyProperty EnablePressScaleProperty =
        DependencyProperty.RegisterAttached(
            "EnablePressScale",
            typeof(bool),
            typeof(FluidMotion),
            new PropertyMetadata(false, OnEnablePressScaleChanged));

    public static bool GetEnablePressScale(DependencyObject obj) => (bool)obj.GetValue(EnablePressScaleProperty);
    public static void SetEnablePressScale(DependencyObject obj, bool value) => obj.SetValue(EnablePressScaleProperty, value);

    public static readonly DependencyProperty PressScaleAmountProperty =
        DependencyProperty.RegisterAttached(
            "PressScaleAmount",
            typeof(double),
            typeof(FluidMotion),
            new PropertyMetadata(0.97));

    public static double GetPressScaleAmount(DependencyObject obj) => (double)obj.GetValue(PressScaleAmountProperty);
    public static void SetPressScaleAmount(DependencyObject obj, double value) => obj.SetValue(PressScaleAmountProperty, value);

    private static readonly DependencyProperty PressSpringProperty =
        DependencyProperty.RegisterAttached(
            "PressSpring",
            typeof(FluidSpring),
            typeof(FluidMotion),
            new PropertyMetadata(null));

    private static void OnEnablePressScaleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element) return;

        if (e.NewValue is true)
        {
            element.PreviewMouseLeftButtonDown += OnElementPointerDown;
            element.PreviewMouseLeftButtonUp += OnElementPointerUp;
            element.MouseLeave += OnElementMouseLeave;
            element.Unloaded += OnElementUnloaded;
        }
        else
        {
            element.PreviewMouseLeftButtonDown -= OnElementPointerDown;
            element.PreviewMouseLeftButtonUp -= OnElementPointerUp;
            element.MouseLeave -= OnElementMouseLeave;
            element.Unloaded -= OnElementUnloaded;
            CleanupPressSpring(element);
        }
    }

    private static FluidSpring GetOrCreatePressSpring(FrameworkElement element)
    {
        if (element.GetValue(PressSpringProperty) is FluidSpring existing)
            return existing;

        var scaleTransform = EnsureScaleTransform(element);
        var spring = new FluidSpring(
            initialValue: 1.0,
            onUpdate: v =>
            {
                scaleTransform.ScaleX = v;
                scaleTransform.ScaleY = v;
            },
            dampingRatio: 1.0,
            response: 0.16);

        element.SetValue(PressSpringProperty, spring);
        return spring;
    }

    private static ScaleTransform EnsureScaleTransform(FrameworkElement element)
    {
        element.RenderTransformOrigin = new Point(0.5, 0.5);

        if (element.RenderTransform is ScaleTransform st && !st.IsFrozen)
            return st;

        if (element.RenderTransform is TransformGroup tg && !tg.IsFrozen)
        {
            foreach (var child in tg.Children)
            {
                if (child is ScaleTransform existing && !existing.IsFrozen)
                    return existing;
            }
            var added = new ScaleTransform(1.0, 1.0);
            tg.Children.Add(added);
            return added;
        }

        var created = new ScaleTransform(1.0, 1.0);
        element.RenderTransform = created;
        return created;
    }

    private static void OnElementPointerDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement element || !element.IsEnabled) return;
        if (FluidSpring.IsReducedMotionEnabled) return;

        var targetScale = GetPressScaleAmount(element);
        GetOrCreatePressSpring(element).AnimateTo(targetScale);
    }

    private static void OnElementPointerUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement element) return;
        if (element.GetValue(PressSpringProperty) is FluidSpring spring)
            spring.AnimateTo(1.0);
    }

    private static void OnElementMouseLeave(object sender, MouseEventArgs e)
    {
        if (sender is not FrameworkElement element) return;
        if (element.GetValue(PressSpringProperty) is FluidSpring spring && spring.Target < 1.0)
            spring.AnimateTo(1.0);
    }

    private static void OnElementUnloaded(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement element)
            CleanupPressSpring(element);
    }

    private static void CleanupPressSpring(FrameworkElement element)
    {
        if (element.GetValue(PressSpringProperty) is FluidSpring spring)
        {
            spring.Stop();
            element.ClearValue(PressSpringProperty);
        }
    }

    /// <summary>
    /// Animates a page or container into view using a critically-damped spring settle
    /// and gentle opacity materialize, respecting reduced-motion settings.
    /// </summary>
    public static void MaterializeElement(FrameworkElement element, double verticalOffset = 10.0)
    {
        if (FluidSpring.IsReducedMotionEnabled)
        {
            var fade = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(160))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            element.BeginAnimation(UIElement.OpacityProperty, fade);
            return;
        }

        var translate = new TranslateTransform(0, verticalOffset);
        element.RenderTransform = translate;
        element.Opacity = 0.0;

        var opacityAnim = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(220))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        element.BeginAnimation(UIElement.OpacityProperty, opacityAnim);

        var spring = new FluidSpring(
            initialValue: verticalOffset,
            onUpdate: y => translate.Y = y,
            dampingRatio: 1.0,
            response: 0.30);
        spring.AnimateTo(0.0);
    }
}
