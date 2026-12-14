using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AutomationFramework.Core.Models;

namespace AutomationFramework.Controls.Controls;

/// <summary>
/// 配方编辑控件：左侧配方列表，右侧名称/版本/参数/步骤编辑表单，底部为新建/保存/激活/删除命令。
/// </summary>
public sealed class RecipeEditor : Control
{
    static RecipeEditor()
    {
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(RecipeEditor),
            new FrameworkPropertyMetadata(typeof(RecipeEditor)));
    }

    public static readonly DependencyProperty ItemsSourceProperty = DependencyProperty.Register(
        nameof(ItemsSource), typeof(System.Collections.IEnumerable), typeof(RecipeEditor), new PropertyMetadata(null));

    public static readonly DependencyProperty SelectedRecipeProperty = DependencyProperty.Register(
        nameof(SelectedRecipe), typeof(Recipe), typeof(RecipeEditor),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public static readonly DependencyProperty EditNameProperty = DependencyProperty.Register(
        nameof(EditName), typeof(string), typeof(RecipeEditor),
        new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public static readonly DependencyProperty EditVersionProperty = DependencyProperty.Register(
        nameof(EditVersion), typeof(string), typeof(RecipeEditor),
        new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public static readonly DependencyProperty StatusTextProperty = DependencyProperty.Register(
        nameof(StatusText), typeof(string), typeof(RecipeEditor), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty ParametersProperty = DependencyProperty.Register(
        nameof(Parameters), typeof(System.Collections.IEnumerable), typeof(RecipeEditor), new PropertyMetadata(null));

    public static readonly DependencyProperty StepsProperty = DependencyProperty.Register(
        nameof(Steps), typeof(System.Collections.IEnumerable), typeof(RecipeEditor), new PropertyMetadata(null));

    public static readonly DependencyProperty NewCommandProperty = DependencyProperty.Register(
        nameof(NewCommand), typeof(ICommand), typeof(RecipeEditor), new PropertyMetadata(null));

    public static readonly DependencyProperty SaveCommandProperty = DependencyProperty.Register(
        nameof(SaveCommand), typeof(ICommand), typeof(RecipeEditor), new PropertyMetadata(null));

    public static readonly DependencyProperty ActivateCommandProperty = DependencyProperty.Register(
        nameof(ActivateCommand), typeof(ICommand), typeof(RecipeEditor), new PropertyMetadata(null));

    public static readonly DependencyProperty DeleteCommandProperty = DependencyProperty.Register(
        nameof(DeleteCommand), typeof(ICommand), typeof(RecipeEditor), new PropertyMetadata(null));

    public System.Collections.IEnumerable? ItemsSource
    {
        get => (System.Collections.IEnumerable?)GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    public Recipe? SelectedRecipe
    {
        get => (Recipe?)GetValue(SelectedRecipeProperty);
        set => SetValue(SelectedRecipeProperty, value);
    }

    public string EditName
    {
        get => (string)GetValue(EditNameProperty);
        set => SetValue(EditNameProperty, value);
    }

    public string EditVersion
    {
        get => (string)GetValue(EditVersionProperty);
        set => SetValue(EditVersionProperty, value);
    }

    public string StatusText
    {
        get => (string)GetValue(StatusTextProperty);
        set => SetValue(StatusTextProperty, value);
    }

    public System.Collections.IEnumerable? Parameters
    {
        get => (System.Collections.IEnumerable?)GetValue(ParametersProperty);
        set => SetValue(ParametersProperty, value);
    }

    public System.Collections.IEnumerable? Steps
    {
        get => (System.Collections.IEnumerable?)GetValue(StepsProperty);
        set => SetValue(StepsProperty, value);
    }

    public ICommand? NewCommand
    {
        get => (ICommand?)GetValue(NewCommandProperty);
        set => SetValue(NewCommandProperty, value);
    }

    public ICommand? SaveCommand
    {
        get => (ICommand?)GetValue(SaveCommandProperty);
        set => SetValue(SaveCommandProperty, value);
    }

    public ICommand? ActivateCommand
    {
        get => (ICommand?)GetValue(ActivateCommandProperty);
        set => SetValue(ActivateCommandProperty, value);
    }

    public ICommand? DeleteCommand
    {
        get => (ICommand?)GetValue(DeleteCommandProperty);
        set => SetValue(DeleteCommandProperty, value);
    }
}
