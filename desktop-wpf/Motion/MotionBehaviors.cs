using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace KhanBabaPos.Wpf;

/// <summary>Central motion timings shared by WPF controls.</summary>
public static class MotionSpecs
{
    public static readonly TimeSpan Quick = TimeSpan.FromMilliseconds(120);
    public static readonly TimeSpan Standard = TimeSpan.FromMilliseconds(220);
    public static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(360);
    public static readonly TimeSpan HoldConfirm = TimeSpan.FromMilliseconds(1050);
    public const double MagneticTravel = 3.5;
    public const bool ReducedMotion = false; // OS setting is read by MotionBehaviors.
}

/// <summary>
/// Reusable, low-amplitude pointer and hold-to-confirm behaviours.
/// These never intercept keyboard shortcuts or barcode scanner input.
/// </summary>
public static class MotionBehaviors
{
    private sealed class ButtonState
    {
        public TranslateTransform Translation { get; } = new();
        public Brush? OriginalBackground { get; set; }
        public object? OriginalToolTip { get; set; }
        public Stopwatch Watch { get; } = new();
        public DispatcherTimer? Timer { get; set; }
        public bool Completed { get; set; }
        public Button? Owner { get; set; }
    }

    private static readonly ConditionalWeakTable<Button, ButtonState> States = new();

    public static readonly DependencyProperty IsMagneticProperty =
        DependencyProperty.RegisterAttached("IsMagnetic", typeof(bool), typeof(MotionBehaviors),
            new PropertyMetadata(false, OnMagneticChanged));

    public static void SetIsMagnetic(DependencyObject element, bool value) => element.SetValue(IsMagneticProperty, value);
    public static bool GetIsMagnetic(DependencyObject element) => (bool)element.GetValue(IsMagneticProperty);

    public static readonly DependencyProperty HoldToConfirmProperty =
        DependencyProperty.RegisterAttached("HoldToConfirm", typeof(bool), typeof(MotionBehaviors),
            new PropertyMetadata(false, OnHoldChanged));

    public static void SetHoldToConfirm(DependencyObject element, bool value) => element.SetValue(HoldToConfirmProperty, value);
    public static bool GetHoldToConfirm(DependencyObject element) => (bool)element.GetValue(HoldToConfirmProperty);

    private static bool ReducedMotion =>
        SystemParameters.ClientAreaAnimation == false ||
        SystemParameters.MinimizeAnimation == false;

    private static ButtonState State(Button button)
    {
        var state = States.GetValue(button, _ => new ButtonState());
        state.Owner = button;
        if (!ReferenceEquals(button.RenderTransform, state.Translation))
        {
            if (button.RenderTransform is Transform existing && existing != Transform.Identity)
            {
                var group = new TransformGroup();
                group.Children.Add(existing);
                group.Children.Add(state.Translation);
                button.RenderTransform = group;
            }
            else button.RenderTransform = state.Translation;
        }
        button.RenderTransformOrigin = new Point(.5, .5);
        return state;
    }

    private static void OnMagneticChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Button button) return;
        if ((bool)e.NewValue)
        {
            _ = State(button);
            button.MouseMove += MagneticMouseMove;
            button.MouseLeave += MagneticMouseLeave;
        }
        else
        {
            button.MouseMove -= MagneticMouseMove;
            button.MouseLeave -= MagneticMouseLeave;
            State(button).Translation.BeginAnimation(TranslateTransform.XProperty, null);
            State(button).Translation.BeginAnimation(TranslateTransform.YProperty, null);
            State(button).Translation.X = State(button).Translation.Y = 0;
        }
    }

    private static void MagneticMouseMove(object sender, MouseEventArgs e)
    {
        if (sender is not Button button || ReducedMotion) return;
        var state = State(button);
        var p = e.GetPosition(button);
        var dx = (p.X - button.ActualWidth / 2) / Math.Max(1, button.ActualWidth);
        var dy = (p.Y - button.ActualHeight / 2) / Math.Max(1, button.ActualHeight);
        state.Translation.X = Math.Clamp(dx * MotionSpecs.MagneticTravel, -MotionSpecs.MagneticTravel, MotionSpecs.MagneticTravel);
        state.Translation.Y = Math.Clamp(dy * MotionSpecs.MagneticTravel, -MotionSpecs.MagneticTravel, MotionSpecs.MagneticTravel);
    }

    private static void MagneticMouseLeave(object sender, MouseEventArgs e)
    {
        if (sender is not Button button) return;
        var transform = State(button).Translation;
        transform.BeginAnimation(TranslateTransform.XProperty, null);
        transform.BeginAnimation(TranslateTransform.YProperty, null);
        if (ReducedMotion) transform.X = transform.Y = 0;
        else
        {
            var x = new System.Windows.Media.Animation.DoubleAnimation(0, MotionSpecs.Quick) { EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut } };
            var y = new System.Windows.Media.Animation.DoubleAnimation(0, MotionSpecs.Quick) { EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut } };
            transform.BeginAnimation(TranslateTransform.XProperty, x);
            transform.BeginAnimation(TranslateTransform.YProperty, y);
        }
    }

    private static void OnHoldChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Button button) return;
        if ((bool)e.NewValue)
        {
            _ = State(button);
            button.PreviewMouseLeftButtonDown += HoldMouseDown;
            button.PreviewMouseLeftButtonUp += HoldMouseUp;
            button.MouseLeave += HoldMouseLeave;
        }
        else
        {
            button.PreviewMouseLeftButtonDown -= HoldMouseDown;
            button.PreviewMouseLeftButtonUp -= HoldMouseUp;
            button.MouseLeave -= HoldMouseLeave;
            ResetHold(button);
        }
    }

    private static void HoldMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Button button || !button.IsEnabled || ReducedMotion) return;
        var state = State(button);
        state.OriginalBackground ??= button.Background;
        state.OriginalToolTip ??= button.ToolTip;
        state.Completed = false;
        state.Watch.Restart();
        button.CaptureMouse();
        state.Timer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        state.Timer.Tick -= HoldTick;
        state.Timer.Tick += HoldTick;
        state.Timer.Start();
        e.Handled = true;
    }

    private static void HoldTick(object? sender, EventArgs e)
    {
        if (sender is not DispatcherTimer timer) return;
        var state = States.Select(x => x.Value).FirstOrDefault(x => ReferenceEquals(x.Timer, timer));
        if (state?.Owner is not Button button) { timer.Stop(); return; }
        var progress = Math.Clamp(state.Watch.Elapsed.TotalMilliseconds / MotionSpecs.HoldConfirm.TotalMilliseconds, 0, 1);
        ApplyProgress(button, state, progress);
        if (progress < 1) return;
        state.Completed = true;
        timer.Stop();
        button.ReleaseMouseCapture();
        RestoreBackground(button, state);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, button));
    }

    private static void HoldMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Button button || ReducedMotion) return;
        var state = State(button);
        if (state.Timer?.IsEnabled == true) ResetHold(button);
        e.Handled = true;
    }

    private static void HoldMouseLeave(object sender, MouseEventArgs e)
    {
        if (sender is Button button && State(button).Timer?.IsEnabled == true) ResetHold(button);
    }

    private static void ApplyProgress(Button button, ButtonState state, double progress)
    {
        var baseColor = state.OriginalBackground is SolidColorBrush solid ? solid.Color : Colors.White;
        var fill = Color.FromArgb(65, 190, 45, 45);
        button.Background = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(1, 0),
            GradientStops = new GradientStopCollection
            {
                new(fill, 0), new(fill, progress),
                new(baseColor, progress), new(baseColor, 1)
            }
        };
        if (button.Content is string label)
            button.ToolTip = $"Hold to confirm • {progress:P0}";
    }

    private static void ResetHold(Button button)
    {
        var state = State(button);
        state.Timer?.Stop();
        state.Watch.Reset();
        if (button.IsMouseCaptured) button.ReleaseMouseCapture();
        RestoreBackground(button, state);
    }

    private static void RestoreBackground(Button button, ButtonState state)
    {
        if (state.OriginalBackground is not null) button.Background = state.OriginalBackground;
        button.ToolTip = state.OriginalToolTip;
    }
}
