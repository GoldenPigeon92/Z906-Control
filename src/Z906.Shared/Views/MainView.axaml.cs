using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Labs.Gif;
using Avalonia.Media;
using Avalonia.Styling;
using Z906.Shared.ViewModels;

namespace Z906.Shared.Views;

public partial class MainView : UserControl
{
    private MainViewModel? _viewModel;
    private TranslateTransform? _pageTransform;
    private readonly Dictionary<Border, (TranslateTransform Transform, CancellationTokenSource Cts)> _pillAnimations = new();

    public MainView()
    {
        InitializeComponent();
        OfflineSticker.Source = GifStreamSource.FromUri(
            new Uri("avares://Z906.Shared/Assets/building-think-sticker.gif"));
        foreach (var pad in new[] { VolumeUpPad, VolumeDownPad, InputUpPad, InputDownPad })
            pad.AddHandler(PointerPressedEvent, new EventHandler<PointerPressedEventArgs>(OnRemotePadPressed), handledEventsToo: true);
        DataContextChanged += OnDataContextChanged;
    }

    private void OnRootSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        var compact = e.NewSize.Width < 520;
        RootGrid.Classes.Set("compact", compact);
        RootGrid.Margin = compact ? new Thickness(12) : new Thickness(24);
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_viewModel is not null)
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;

        _viewModel = DataContext as MainViewModel;

        if (_viewModel is not null)
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.CurrentSection) ||
            e.PropertyName == nameof(MainViewModel.CurrentLayout))
            _ = AnimatePageAsync();
    }

    private async Task AnimatePageAsync()
    {
        if (PageHost is null)
            return;

        if (_pageTransform is null)
        {
            _pageTransform = new TranslateTransform(0, 10);
            PageHost.RenderTransform = _pageTransform;
        }

        var fade = new Animation
        {
            Duration = TimeSpan.FromMilliseconds(200),
            Easing = new CubicEaseOut(),
            Children =
            {
                new KeyFrame
                {
                    Cue = new Cue(0d),
                    Setters = { new Setter(Visual.OpacityProperty, 0d) },
                },
                new KeyFrame
                {
                    Cue = new Cue(1d),
                    Setters = { new Setter(Visual.OpacityProperty, 1d) },
                },
            },
        };

        var slide = new Animation
        {
            Duration = TimeSpan.FromMilliseconds(220),
            Easing = new CubicEaseOut(),
            Children =
            {
                new KeyFrame
                {
                    Cue = new Cue(0d),
                    Setters = { new Setter(TranslateTransform.YProperty, 10d) },
                },
                new KeyFrame
                {
                    Cue = new Cue(1d),
                    Setters = { new Setter(TranslateTransform.YProperty, 0d) },
                },
            },
        };

        await Task.WhenAll(fade.RunAsync(PageHost), slide.RunAsync(_pageTransform));
    }

    private async void OnRemotePadPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Button button)
            return;

        var tag = button.Tag as string;
        var pill = tag?.StartsWith("Volume", StringComparison.Ordinal) == true ? VolumePill : InputPill;
        var direction = tag?.EndsWith("Down", StringComparison.Ordinal) == true ? 1d : -1d;
        if (pill is null)
            return;

        if (_pillAnimations.TryGetValue(pill, out var active))
            active.Cts.Cancel();

        var transform = new TranslateTransform(0, 0);
        var cts = new CancellationTokenSource();
        _pillAnimations[pill] = (transform, cts);
        pill.RenderTransform = transform;

        var offset = direction * 13d;

        var pull = new Animation
        {
            Duration = TimeSpan.FromMilliseconds(110),
            Easing = new CubicEaseOut(),
            FillMode = FillMode.Forward,
            Children =
            {
                new KeyFrame
                {
                    Cue = new Cue(0d),
                    Setters = { new Setter(TranslateTransform.YProperty, 0d) },
                },
                new KeyFrame
                {
                    Cue = new Cue(1d),
                    Setters = { new Setter(TranslateTransform.YProperty, offset) },
                },
            },
        };

        var snap = new Animation
        {
            Duration = TimeSpan.FromMilliseconds(240),
            Easing = new BackEaseOut(),
            FillMode = FillMode.Forward,
            Children =
            {
                new KeyFrame
                {
                    Cue = new Cue(0d),
                    Setters = { new Setter(TranslateTransform.YProperty, offset) },
                },
                new KeyFrame
                {
                    Cue = new Cue(1d),
                    Setters = { new Setter(TranslateTransform.YProperty, 0d) },
                },
            },
        };

        try
        {
            await pull.RunAsync(pill, cts.Token);
            await snap.RunAsync(pill, cts.Token);
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            cts.Dispose();
            if (_pillAnimations.TryGetValue(pill, out var current) && ReferenceEquals(current.Cts, cts))
            {
                _pillAnimations.Remove(pill);
                pill.RenderTransform = null;
            }
        }
    }
}
