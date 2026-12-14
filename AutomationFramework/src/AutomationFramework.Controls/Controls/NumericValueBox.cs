using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace AutomationFramework.Controls.Controls;

/// <summary>带上下微调与单位的数值输入控件，支持键盘上下键、滚轮与回车/失焦提交。</summary>
public sealed class NumericValueBox : Control
{
    static NumericValueBox()
    {
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(NumericValueBox),
            new FrameworkPropertyMetadata(typeof(NumericValueBox)));
    }

    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(NumericValueBox),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnValueChanged));

    public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register(
        nameof(Minimum), typeof(double), typeof(NumericValueBox), new PropertyMetadata(double.MinValue));

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(double), typeof(NumericValueBox), new PropertyMetadata(double.MaxValue));

    public static readonly DependencyProperty IncrementProperty = DependencyProperty.Register(
        nameof(Increment), typeof(double), typeof(NumericValueBox), new PropertyMetadata(1d));

    public static readonly DependencyProperty UnitProperty = DependencyProperty.Register(
        nameof(Unit), typeof(string), typeof(NumericValueBox), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty DecimalsProperty = DependencyProperty.Register(
        nameof(Decimals), typeof(int), typeof(NumericValueBox), new PropertyMetadata(2));

    public static readonly DependencyProperty PlaceholderProperty = DependencyProperty.Register(
        nameof(Placeholder), typeof(string), typeof(NumericValueBox), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty IncreaseCommandProperty = DependencyProperty.Register(
        nameof(IncreaseCommand), typeof(ICommand), typeof(NumericValueBox), new PropertyMetadata(null));

    public static readonly DependencyProperty DecreaseCommandProperty = DependencyProperty.Register(
        nameof(DecreaseCommand), typeof(ICommand), typeof(NumericValueBox), new PropertyMetadata(null));

    private ButtonBase? _increaseButton;
    private ButtonBase? _decreaseButton;
    private TextBox? _textBox;
    private bool _updatingText;

    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public double Minimum
    {
        get => (double)GetValue(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    public double Maximum
    {
        get => (double)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public double Increment
    {
        get => (double)GetValue(IncrementProperty);
        set => SetValue(IncrementProperty, value);
    }

    public string Unit
    {
        get => (string)GetValue(UnitProperty);
        set => SetValue(UnitProperty, value);
    }

    public int Decimals
    {
        get => (int)GetValue(DecimalsProperty);
        set => SetValue(DecimalsProperty, value);
    }

    public string Placeholder
    {
        get => (string)GetValue(PlaceholderProperty);
        set => SetValue(PlaceholderProperty, value);
    }

    public ICommand? IncreaseCommand
    {
        get => (ICommand?)GetValue(IncreaseCommandProperty);
        set => SetValue(IncreaseCommandProperty, value);
    }

    public ICommand? DecreaseCommand
    {
        get => (ICommand?)GetValue(DecreaseCommandProperty);
        set => SetValue(DecreaseCommandProperty, value);
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();

        if (_textBox is not null)
        {
            _textBox.TextChanged -= OnTextChanged;
            _textBox.LostFocus -= OnTextBoxLostFocus;
            _textBox.PreviewKeyDown -= OnTextBoxKeyDown;
            _textBox.PreviewMouseWheel -= OnTextBoxMouseWheel;
        }

        if (_increaseButton is not null)
        {
            _increaseButton.Click -= OnIncreaseClick;
        }

        if (_decreaseButton is not null)
        {
            _decreaseButton.Click -= OnDecreaseClick;
        }

        _textBox = GetTemplateChild("PART_TextBox") as TextBox;
        if (_textBox is not null)
        {
            _textBox.TextChanged += OnTextChanged;
            _textBox.LostFocus += OnTextBoxLostFocus;
            _textBox.PreviewKeyDown += OnTextBoxKeyDown;
            _textBox.PreviewMouseWheel += OnTextBoxMouseWheel;
        }

        _increaseButton = GetTemplateChild("PART_Increase") as ButtonBase;
        _decreaseButton = GetTemplateChild("PART_Decrease") as ButtonBase;
        if (_increaseButton is not null)
        {
            _increaseButton.Click += OnIncreaseClick;
        }

        if (_decreaseButton is not null)
        {
            _decreaseButton.Click += OnDecreaseClick;
        }

        UpdateText();
    }

    public void Increase() => ApplyValue(Value + Increment, executeCommand: true);

    public void Decrease() => ApplyValue(Value - Increment, executeCommand: true);

    private void OnIncreaseClick(object sender, RoutedEventArgs e)
    {
        Focus();
        Increase();
        e.Handled = true;
    }

    private void OnDecreaseClick(object sender, RoutedEventArgs e)
    {
        Focus();
        Decrease();
        e.Handled = true;
    }

    private void OnTextBoxKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Up:
                Increase();
                e.Handled = true;
                break;
            case Key.Down:
                Decrease();
                e.Handled = true;
                break;
            case Key.Enter:
                CommitText();
                e.Handled = true;
                break;
        }
    }

    private void OnTextBoxMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (IsKeyboardFocusWithin)
        {
            ApplyValue(Value + (e.Delta > 0 ? Increment : -Increment), executeCommand: false);
            e.Handled = true;
        }
    }

    private void OnTextBoxLostFocus(object sender, RoutedEventArgs e) => CommitText();

    private void ApplyValue(double value, bool executeCommand)
    {
        var previous = Value;
        var clamped = Clamp(value);
        if (double.IsNaN(clamped) || Math.Abs(clamped - previous) < double.Epsilon)
        {
            return;
        }

        BindingAware.SetValue(this, ValueProperty, clamped);
        UpdateText();

        if (!executeCommand)
        {
            return;
        }

        if (clamped > previous)
        {
            IncreaseCommand?.Execute(clamped);
        }
        else if (clamped < previous)
        {
            DecreaseCommand?.Execute(clamped);
        }
    }

    private static void OnValueChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is NumericValueBox box)
        {
            box.UpdateText();
        }
    }

    private void CommitText()
    {
        if (_textBox is null || !TryParse(_textBox.Text, out var value))
        {
            UpdateText();
            return;
        }

        BindingAware.SetValue(this, ValueProperty, Clamp(value));
        UpdateText();
    }

    private void UpdateText()
    {
        // 编辑框获得焦点时不改写文本，避免输入过程被格式化打断。
        if (_textBox is null || _textBox.IsKeyboardFocused)
        {
            return;
        }

        _updatingText = true;
        try
        {
            _textBox.Text = Value.ToString($"F{Math.Max(0, Decimals)}", CultureInfo.CurrentCulture);
        }
        finally
        {
            _updatingText = false;
        }
    }

    private void OnTextChanged(object sender, TextChangedEventArgs args)
    {
        if (_updatingText || _textBox is null || !TryParse(_textBox.Text, out var value))
        {
            return;
        }

        // 输入过程中只同步数值，不夹取范围，等失焦时再修正文本。
        BindingAware.SetValue(this, ValueProperty, value);
    }

    private bool TryParse(string? text, out double value)
    {
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value) ||
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
        {
            return !double.IsInfinity(value);
        }

        value = 0;
        return false;
    }

    private double Clamp(double value) =>
        double.IsNaN(value) ? 0 : Math.Max(Minimum, Math.Min(Maximum, value));
}
