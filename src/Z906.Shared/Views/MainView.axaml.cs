using System;
using System.ComponentModel;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Labs.Gif;
using Avalonia.Media;
using Avalonia.Styling;
using Z906.Shared.ViewModels;

namespace Z906.Shared.Views;

public partial class MainView : UserControl
{
    private MainViewModel? _viewModel;
    private TranslateTransform? _pageTransform;

    public MainView()
    {
        InitializeComponent();
        OfflineSticker.Source = GifStreamSource.FromUri(
            new Uri("avares://Z906.Shared/Assets/building-think-sticker.gif"));
        DataContextChanged += OnDataContextChanged;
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
        if (e.PropertyName == nameof(MainViewModel.CurrentSection))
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
}
