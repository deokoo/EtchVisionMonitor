using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AutomationFramework.Core.Models;

namespace AutomationFramework.Controls.Controls;

/// <summary>相机画面显示控件，直接从 CameraFrame 字节数据生成位图；无图像时显示占位提示。</summary>
public sealed class CameraViewport : Control
{
    static CameraViewport()
    {
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(CameraViewport),
            new FrameworkPropertyMetadata(typeof(CameraViewport)));
    }

    public static readonly DependencyProperty FrameProperty = DependencyProperty.Register(
        nameof(Frame), typeof(CameraFrame), typeof(CameraViewport),
        new PropertyMetadata(null, OnFrameChanged));

    public static readonly DependencyProperty PlaceholderTextProperty = DependencyProperty.Register(
        nameof(PlaceholderText), typeof(string), typeof(CameraViewport), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty OverlayTextProperty = DependencyProperty.Register(
        nameof(OverlayText), typeof(string), typeof(CameraViewport), new PropertyMetadata(string.Empty));

    private static readonly DependencyPropertyKey HasFramePropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(HasFrame), typeof(bool), typeof(CameraViewport), new PropertyMetadata(false));

    public static readonly DependencyProperty HasFrameProperty = HasFramePropertyKey.DependencyProperty;

    private Image? _image;

    public CameraFrame? Frame
    {
        get => (CameraFrame?)GetValue(FrameProperty);
        set => SetValue(FrameProperty, value);
    }

    public string PlaceholderText
    {
        get => (string)GetValue(PlaceholderTextProperty);
        set => SetValue(PlaceholderTextProperty, value);
    }

    public string OverlayText
    {
        get => (string)GetValue(OverlayTextProperty);
        set => SetValue(OverlayTextProperty, value);
    }

    public bool HasFrame => (bool)GetValue(HasFrameProperty);

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _image = GetTemplateChild("PART_Image") as Image;
        UpdateImage();
    }

    private static void OnFrameChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is CameraViewport viewport)
        {
            viewport.SetValue(HasFramePropertyKey, args.NewValue is not null);
            viewport.UpdateImage();
        }
    }

    private void UpdateImage()
    {
        if (_image is null)
        {
            return;
        }

        if (Frame is not { } frame)
        {
            _image.Source = null;
            return;
        }

        var format = frame.PixelFormat switch
        {
            "RGB24" => PixelFormats.Rgb24,
            "BGR24" => PixelFormats.Bgr24,
            "Bgra32" => PixelFormats.Bgra32,
            _ => PixelFormats.Gray8
        };

        var bytesPerPixel = format.BitsPerPixel / 8;
        var stride = frame.Width * bytesPerPixel;
        var expectedLength = stride * frame.Height;
        if (frame.Width <= 0 || frame.Height <= 0 || frame.Data.Length < expectedLength)
        {
            return;
        }

        var bitmap = BitmapSource.Create(
            frame.Width,
            frame.Height,
            96,
            96,
            format,
            null,
            frame.Data,
            stride);
        bitmap.Freeze();

        _image.Source = bitmap;
    }
}
