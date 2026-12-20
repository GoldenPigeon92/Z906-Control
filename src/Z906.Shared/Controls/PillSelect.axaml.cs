using System;
using System.Collections;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;

namespace Z906.Shared.Controls;

public partial class PillSelect : UserControl
{
    public static readonly StyledProperty<IEnumerable?> ItemsProperty =
        AvaloniaProperty.Register<PillSelect, IEnumerable?>(nameof(Items));

    public static readonly StyledProperty<object?> SelectedItemProperty =
        AvaloniaProperty.Register<PillSelect, object?>(nameof(SelectedItem), defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);

    public static readonly StyledProperty<bool> IsOpenProperty =
        AvaloniaProperty.Register<PillSelect, bool>(nameof(IsOpen));

    public static readonly StyledProperty<ITransform?> ChevronTransformProperty =
        AvaloniaProperty.Register<PillSelect, ITransform?>(nameof(ChevronTransform));

    public static readonly StyledProperty<double> HeaderOpacityProperty =
        AvaloniaProperty.Register<PillSelect, double>(nameof(HeaderOpacity), 1d);

    private Popup? _popup;
    private Border? _popupBorder;
    private Border? _headerBorder;
    private bool _isAnimating;

    public PillSelect()
    {
        InitializeComponent();
        ChevronTransform = new RotateTransform(0);
        _popup = this.FindControl<Popup>("OptionsPopup");
        _popupBorder = this.FindControl<Border>("PopupBorder");
        _headerBorder = this.FindControl<Border>("HeaderBorder");
        if (_popup is not null)
        {
            _popup.PlacementTarget = _headerBorder;
            _popup.CustomPopupPlacementCallback = PlaceOverHeader;
            _popup.Closed += OnPopupClosed;
        }
    }

    public IEnumerable? Items
    {
        get => GetValue(ItemsProperty);
        set => SetValue(ItemsProperty, value);
    }

    public object? SelectedItem
    {
        get => GetValue(SelectedItemProperty);
        set => SetValue(SelectedItemProperty, value);
    }

    public bool IsOpen
    {
        get => GetValue(IsOpenProperty);
        set => SetValue(IsOpenProperty, value);
    }

    public ITransform? ChevronTransform
    {
        get => GetValue(ChevronTransformProperty);
        set => SetValue(ChevronTransformProperty, value);
    }

    public double HeaderOpacity
    {
        get => GetValue(HeaderOpacityProperty);
        set => SetValue(HeaderOpacityProperty, value);
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private void PlaceOverHeader(CustomPopupPlacement parameters)
    {
        parameters.Anchor = PopupAnchor.TopLeft;
        parameters.Gravity = PopupGravity.BottomRight;
        parameters.Offset = default;
    }

    private async void OnHeaderPressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
        if (_isAnimating || _popup is null || _popupBorder is null)
            return;

        if (_popup.IsOpen)
            await CloseAsync();
        else
            await OpenAsync();
    }

    private async void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_popup?.IsOpen == true && e.AddedItems.Count > 0)
            await CloseAsync();
    }

    private void OnPopupClosed(object? sender, EventArgs e)
    {
        if (_isAnimating)
            return;
        IsOpen = false;
        HeaderOpacity = 1;
        ChevronTransform = new RotateTransform(0);
        if (_popupBorder is not null)
            _popupBorder.RenderTransform = new ScaleTransform(1, 0.2);
    }

    private async Task OpenAsync()
    {
        if (_popup is null || _popupBorder is null || _headerBorder is null)
            return;

        _isAnimating = true;
        try
        {
            IsOpen = true;
            HeaderOpacity = 0;
            ChevronTransform = new RotateTransform(180);
            _popup.PlacementTarget = _headerBorder;
            _popup.MinWidth = _headerBorder.Bounds.Width;
            _popup.MaxWidth = _headerBorder.Bounds.Width;
            _popup.IsOpen = true;
            _popupBorder.Opacity = 1;
            _popupBorder.RenderTransform = new ScaleTransform(1, 0.2);
            await AnimateScaleAsync(_popupBorder, 0.2, 1, TimeSpan.FromMilliseconds(180));
        }
        finally
        {
            _isAnimating = false;
        }
    }

    private async Task CloseAsync()
    {
        if (_popup is null || _popupBorder is null)
            return;

        _isAnimating = true;
        try
        {
            await AnimateScaleAsync(_popupBorder, 1, 0.2, TimeSpan.FromMilliseconds(140));
            _popup.IsOpen = false;
            IsOpen = false;
            HeaderOpacity = 1;
            ChevronTransform = new RotateTransform(0);
        }
        finally
        {
            _isAnimating = false;
        }
    }

    private static Task AnimateScaleAsync(Control target, double from, double to, TimeSpan duration)
    {
        var animation = new Animation
        {
            Duration = duration,
            Easing = new CubicEaseOut(),
            FillMode = FillMode.Forward,
            Children =
            {
                new KeyFrame
                {
                    Cue = new Cue(0d),
                    Setters =
                    {
                        new Setter(ScaleTransform.ScaleYProperty, from),
                        new Setter(Visual.OpacityProperty, 0.96d),
                    }
                },
                new KeyFrame
                {
                    Cue = new Cue(1d),
                    Setters =
                    {
                        new Setter(ScaleTransform.ScaleYProperty, to),
                        new Setter(Visual.OpacityProperty, 1d),
                    }
                }
            }
        };

        return animation.RunAsync(target);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsOpenProperty && !_isAnimating)
        {
            HeaderOpacity = IsOpen ? 0 : 1;
            ChevronTransform = new RotateTransform(IsOpen ? 180 : 0);
        }
    }
}
