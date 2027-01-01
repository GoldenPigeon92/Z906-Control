using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;

namespace Z906.Desktop.Controls;

public partial class SettingsSection : UserControl
{
    public static readonly StyledProperty<string> TitleProperty =
        AvaloniaProperty.Register<SettingsSection, string>(nameof(Title));

    public static readonly StyledProperty<string> SubtitleProperty =
        AvaloniaProperty.Register<SettingsSection, string>(nameof(Subtitle));

    public static readonly StyledProperty<string> IconProperty =
        AvaloniaProperty.Register<SettingsSection, string>(nameof(Icon));

    public static readonly StyledProperty<bool> IsExpandedProperty =
        AvaloniaProperty.Register<SettingsSection, bool>(nameof(IsExpanded));

    public static readonly StyledProperty<ITransform?> ChevronTransformProperty =
        AvaloniaProperty.Register<SettingsSection, ITransform?>(nameof(ChevronTransform));

    public static readonly StyledProperty<object?> SectionContentProperty =
        AvaloniaProperty.Register<SettingsSection, object?>(nameof(SectionContent));

    public static readonly DirectProperty<SettingsSection, bool> HasSubtitleProperty =
        AvaloniaProperty.RegisterDirect<SettingsSection, bool>(nameof(HasSubtitle), o => o.HasSubtitle);

    private Path? _icon;
    private Border? _content;
    private bool _isAnimating;

    public SettingsSection()
    {
        InitializeComponent();
        ChevronTransform = new RotateTransform(0);
        _icon = this.FindControl<Path>("SectionIcon");
        _content = this.FindControl<Border>("ContentBorder");
    }

    public string Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string Subtitle
    {
        get => GetValue(SubtitleProperty);
        set => SetValue(SubtitleProperty, value);
    }

    public string Icon
    {
        get => GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    public bool HasSubtitle => !string.IsNullOrEmpty(Subtitle);

    public bool IsExpanded
    {
        get => GetValue(IsExpandedProperty);
        set => SetValue(IsExpandedProperty, value);
    }

    public ITransform? ChevronTransform
    {
        get => GetValue(ChevronTransformProperty);
        set => SetValue(ChevronTransformProperty, value);
    }

    public object? SectionContent
    {
        get => GetValue(SectionContentProperty);
        set => SetValue(SectionContentProperty, value);
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private async void OnHeaderClick(object? sender, RoutedEventArgs e)
    {
        if (_isAnimating || _content is null)
        {
            IsExpanded = !IsExpanded;
            return;
        }

        _isAnimating = true;
        try
        {
            if (IsExpanded)
            {
                await AnimateContentAsync(_content, 1d, 0d, 0d, -4d, TimeSpan.FromMilliseconds(110));
                IsExpanded = false;
            }
            else
            {
                IsExpanded = true;
                _content.Opacity = 0d;
                _content.RenderTransform = new TranslateTransform(0, -6);
                await AnimateContentAsync(_content, 0d, 1d, -6d, 0d, TimeSpan.FromMilliseconds(180));
            }
        }
        finally
        {
            _isAnimating = false;
        }
    }

    private static Task AnimateContentAsync(Border target, double fromOpacity, double toOpacity, double fromY, double toY, TimeSpan duration)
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
                        new Setter(Visual.OpacityProperty, fromOpacity),
                        new Setter(TranslateTransform.YProperty, fromY),
                    }
                },
                new KeyFrame
                {
                    Cue = new Cue(1d),
                    Setters =
                    {
                        new Setter(Visual.OpacityProperty, toOpacity),
                        new Setter(TranslateTransform.YProperty, toY),
                    }
                }
            }
        };

        return animation.RunAsync(target);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsExpandedProperty)
            ChevronTransform = new RotateTransform(IsExpanded ? 180 : 0);
        else if (change.Property == SubtitleProperty)
            RaisePropertyChanged(HasSubtitleProperty,
                !string.IsNullOrEmpty(change.OldValue as string), HasSubtitle);
        else if (change.Property == IconProperty && _icon is not null)
            _icon.Data = string.IsNullOrEmpty(Icon) ? null : Geometry.Parse(Icon);
    }
}
