using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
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
    /// <summary>Set by device policy on low-end hardware.</summary>
    public static bool ForceReducedMotion { get; set; }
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
        public bool OriginalToolTipCaptured { get; set; }
    }

    private static readonly ConditionalWeakTable<Button, ButtonState> States = new();
    private sealed class ProgressState { public object? Content; public double MinWidth; public bool IsEnabled; public bool Captured; }
    private static readonly ConditionalWeakTable<Button, ProgressState> ProgressStates = new();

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

    public static readonly DependencyProperty IsToggleSquashEnabledProperty =
        DependencyProperty.RegisterAttached("IsToggleSquashEnabled", typeof(bool), typeof(MotionBehaviors),
            new PropertyMetadata(false, OnToggleSquashChanged));

    public static void SetIsToggleSquashEnabled(DependencyObject element, bool value) => element.SetValue(IsToggleSquashEnabledProperty, value);
    public static bool GetIsToggleSquashEnabled(DependencyObject element) => (bool)element.GetValue(IsToggleSquashEnabledProperty);

    public static readonly DependencyProperty IsTabPillGlideEnabledProperty =
        DependencyProperty.RegisterAttached("IsTabPillGlideEnabled", typeof(bool), typeof(MotionBehaviors),
            new PropertyMetadata(false, OnTabPillChanged));

    public static void SetIsTabPillGlideEnabled(DependencyObject element, bool value) => element.SetValue(IsTabPillGlideEnabledProperty, value);
    public static bool GetIsTabPillGlideEnabled(DependencyObject element) => (bool)element.GetValue(IsTabPillGlideEnabledProperty);

    private static void OnToggleSquashChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ToggleButton toggle) return;
        if ((bool)e.NewValue)
        {
            toggle.Checked += ToggleSquashChanged;
            toggle.Unchecked += ToggleSquashChanged;
        }
        else
        {
            toggle.Checked -= ToggleSquashChanged;
            toggle.Unchecked -= ToggleSquashChanged;
        }
    }

    private static void ToggleSquashChanged(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton toggle) return;
        var scale = EnsureScaleX(toggle);
        if (ReducedMotion) { scale.ScaleX = 1; return; }
        var animation = new System.Windows.Media.Animation.DoubleAnimation
        {
            From = 1, To = 1.16, Duration = TimeSpan.FromMilliseconds(160),
            AutoReverse = true, FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop,
            EasingFunction = new System.Windows.Media.Animation.BackEase { Amplitude = .18, EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
        };
        animation.Completed += (_, _) => scale.ScaleX = 1;
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
    }

    private static void OnTabPillChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TabControl tabs) return;
        if ((bool)e.NewValue) tabs.SelectionChanged += TabPillSelectionChanged;
        else tabs.SelectionChanged -= TabPillSelectionChanged;
    }

    private static void TabPillSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is not TabControl tabs || !ReferenceEquals(e.OriginalSource, tabs) || tabs.SelectedItem is not TabItem selected) return;
        foreach (var oldTab in e.RemovedItems.OfType<TabItem>())
        {
            oldTab.Background = SystemColors.ControlBrush;
            oldTab.BorderBrush = SystemColors.ControlDarkBrush;
        }
        selected.Background = new SolidColorBrush(Color.FromRgb(222, 239, 230));
        selected.BorderBrush = new SolidColorBrush(Color.FromRgb(89, 133, 112));
        selected.BorderThickness = new Thickness(1);
        selected.RenderTransformOrigin = new Point(.5, .5);
        var scale = EnsureScaleX(selected);
        if (ReducedMotion) { scale.ScaleX = 1; return; }
        var animation = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames
        {
            Duration = MotionSpecs.Settle,
            FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop
        };
        animation.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(.94, System.Windows.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.Zero)));
        animation.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(1.06, System.Windows.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(110))));
        animation.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(1.0, System.Windows.Media.Animation.KeyTime.FromTimeSpan(MotionSpecs.Settle)));
        animation.Completed += (_, _) => scale.ScaleX = 1;
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
    }

    private static ScaleTransform EnsureScaleX(FrameworkElement element)
    {
        if (element.RenderTransform is ScaleTransform scale) return scale;
        scale = new ScaleTransform(1, 1);
        if (element.RenderTransform is Transform existing && existing != Transform.Identity)
        {
            var group = new TransformGroup();
            group.Children.Add(existing);
            group.Children.Add(scale);
            element.RenderTransform = group;
        }
        else element.RenderTransform = scale;
        return scale;
    }

    public static readonly DependencyProperty IsSkeletonLoadingProperty =
        DependencyProperty.RegisterAttached("IsSkeletonLoading", typeof(bool), typeof(MotionBehaviors),
            new PropertyMetadata(false, OnSkeletonLoadingChanged));

    public static void SetIsSkeletonLoading(DependencyObject element, bool value) => element.SetValue(IsSkeletonLoadingProperty, value);
    public static bool GetIsSkeletonLoading(DependencyObject element) => (bool)element.GetValue(IsSkeletonLoadingProperty);

    private static void OnSkeletonLoadingChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element) return;
        if ((bool)e.NewValue)
        {
            element.Visibility = Visibility.Visible;
            if (!ReducedMotion)
            {
                element.BeginAnimation(UIElement.OpacityProperty,
                    new System.Windows.Media.Animation.DoubleAnimation(.62, 1, TimeSpan.FromMilliseconds(720))
                    { AutoReverse = true, RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever });
            }
            else element.Opacity = 1;
        }
        else
        {
            element.BeginAnimation(UIElement.OpacityProperty, null);
            if (ReducedMotion)
            {
                element.Opacity = 1;
                element.Visibility = Visibility.Collapsed;
            }
            else
            {
                var fade = new System.Windows.Media.Animation.DoubleAnimation(0, MotionSpecs.Standard)
                {
                    EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
                };
                fade.Completed += (_, _) =>
                {
                    element.BeginAnimation(UIElement.OpacityProperty, null);
                    element.Opacity = 1;
                    element.Visibility = Visibility.Collapsed;
                };
                element.BeginAnimation(UIElement.OpacityProperty, fade);
            }
        }
    }

    public static readonly DependencyProperty IsProgressActiveProperty =
        DependencyProperty.RegisterAttached("IsProgressActive", typeof(bool), typeof(MotionBehaviors),
            new PropertyMetadata(false, OnProgressChanged));

    public static void SetIsProgressActive(DependencyObject element, bool value) => element.SetValue(IsProgressActiveProperty, value);
    public static bool GetIsProgressActive(DependencyObject element) => (bool)element.GetValue(IsProgressActiveProperty);

    private static void OnProgressChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Button button) return;
        var state = ProgressStates.GetValue(button, _ => new ProgressState());
        if ((bool)e.NewValue)
        {
            if (!state.Captured)
            {
                state.Content = button.Content;
                state.MinWidth = button.MinWidth;
                state.IsEnabled = button.IsEnabled;
                state.Captured = true;
            }
            var content = new StackPanel { Orientation = Orientation.Vertical, HorizontalAlignment = HorizontalAlignment.Center };
            content.Children.Add(new TextBlock { Text = "Working…", HorizontalAlignment = HorizontalAlignment.Center, FontSize = 11 });
            content.Children.Add(new ProgressBar { IsIndeterminate = true, Width = 104, Height = 4, Margin = new Thickness(0, 3, 0, 0) });
            button.Content = content;
            if (ReducedMotion) button.MinWidth = Math.Max(button.ActualWidth, 120);
            else button.BeginAnimation(FrameworkElement.MinWidthProperty,
                new System.Windows.Media.Animation.DoubleAnimation(Math.Max(button.ActualWidth, 120), MotionSpecs.Standard)
                { EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut } });
            button.IsEnabled = false;
        }
        else if (state.Captured)
        {
            button.Content = state.Content;
            button.BeginAnimation(FrameworkElement.MinWidthProperty, null);
            button.MinWidth = state.MinWidth;
            button.IsEnabled = state.IsEnabled;
            state.Captured = false;
        }
    }

    private static bool ReducedMotion =>
        MotionSpecs.ForceReducedMotion || SystemParameters.ClientAreaAnimation == false ||
        SystemParameters.MinimizeAnimation == false;

    private static ButtonState State(Button button)
    {
        var state = States.GetValue(button, _ => new ButtonState());
        state.Owner = button;
        var alreadyAttached = ReferenceEquals(button.RenderTransform, state.Translation) ||
            button.RenderTransform is TransformGroup current && current.Children.Contains(state.Translation);
        if (!alreadyAttached)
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
        if (sender is not Button button || !button.IsEnabled) return;
        var state = State(button);
        state.OriginalBackground ??= button.Background;
        if (!state.OriginalToolTipCaptured) { state.OriginalToolTip = button.ToolTip; state.OriginalToolTipCaptured = true; }
        state.Completed = false;
        state.Watch.Restart();
        button.CaptureMouse();
        if (state.Timer is null)
        {
            state.Timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            state.Timer.Tick += (_, _) => HoldTick(button);
        }
        state.Timer.Start();
        e.Handled = true;
    }

    private static void HoldTick(Button button)
    {
        var state = State(button);
        var progress = Math.Clamp(state.Watch.Elapsed.TotalMilliseconds / MotionSpecs.HoldConfirm.TotalMilliseconds, 0, 1);
        if (!ReducedMotion) ApplyProgress(button, state, progress);
        if (progress < 1) return;
        state.Completed = true;
        state.Timer?.Stop();
        button.ReleaseMouseCapture();
        RestoreBackground(button, state);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, button));
    }

    private static void HoldMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Button button) return;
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
