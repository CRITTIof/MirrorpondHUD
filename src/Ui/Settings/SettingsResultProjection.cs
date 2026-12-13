using System.Collections.Generic;
using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace MirrorpondHUD.Ui;

/// <summary>临时借用原设置控件，保留输入、绑定与提交对象；退出结果页时归还原插槽。</summary>
internal sealed class SettingsResultProjection
{
    readonly List<Slot> _slots = new();

    sealed class Slot
    {
        internal FrameworkElement Element;
        internal Panel Parent;
        internal Border Placeholder;
        internal bool InheritedContext;
        internal bool InheritedEnabled;
        internal FrameworkElement VisibilityHost;
    }

    internal bool Move(FrameworkElement element, Panel destination)
    {
        if (element.Parent is not Panel parent) return false;
        int index = parent.Children.IndexOf(element);
        var slot = new Slot
        {
            Element = element,
            Parent = parent,
            Placeholder = new Border { Visibility = Visibility.Collapsed },
            InheritedContext = element.ReadLocalValue(FrameworkElement.DataContextProperty) == DependencyProperty.UnsetValue,
            InheritedEnabled = element.ReadLocalValue(UIElement.IsEnabledProperty) == DependencyProperty.UnsetValue,
            VisibilityHost = destination.Parent as Border ?? (FrameworkElement)destination,
        };
        // 卡片编辑器的 DataContext 由上层模板的逐项上下文提供；控件移出模板后若继续继承，
        // 会改跟结果页的 DataContext，绑定就换到另一棵树的同名属性上。
        // 这里把「移出前的继承值」取出来写成局部值（真正切断继承），Restore 时再 ClearValue 还回继承。
        if (slot.InheritedContext)
        {
            object inheritedContext = element.DataContext;
            element.SetValue(FrameworkElement.DataContextProperty, inheritedContext);
        }
        if (slot.InheritedEnabled) element.SetBinding(UIElement.IsEnabledProperty, new Binding(nameof(UIElement.IsEnabled)) { Source = parent });
        var visibility = new MultiBinding { Converter = ResultVisibility.Instance };
        visibility.Bindings.Add(new Binding(nameof(UIElement.Visibility)) { Source = element });
        // 只沿原逻辑父链取显隐，折叠分区仍可被搜索；Tabs 为结果页临时隐藏不参与条件。
        for (FrameworkElement ancestor = parent; ancestor is not null && ancestor is not TabItem;
             ancestor = ancestor.Parent as FrameworkElement ?? LogicalTreeHelper.GetParent(ancestor) as FrameworkElement)
            visibility.Bindings.Add(new Binding(nameof(UIElement.Visibility)) { Source = ancestor });
        slot.VisibilityHost.SetBinding(UIElement.VisibilityProperty, visibility);
        parent.Children.RemoveAt(index);
        parent.Children.Insert(index, slot.Placeholder);
        destination.Children.Add(element);
        _slots.Add(slot);
        return true;
    }

    internal void Restore()
    {
        foreach (Slot slot in _slots)
        {
            if (slot.Element.Parent is Panel destination) destination.Children.Remove(slot.Element);
            int index = slot.Parent.Children.IndexOf(slot.Placeholder);
            slot.Parent.Children.Remove(slot.Placeholder);
            slot.Parent.Children.Insert(index, slot.Element);
            if (slot.InheritedContext) slot.Element.ClearValue(FrameworkElement.DataContextProperty);
            if (slot.InheritedEnabled) slot.Element.ClearValue(UIElement.IsEnabledProperty);
            BindingOperations.ClearBinding(slot.VisibilityHost, UIElement.VisibilityProperty);
        }
        _slots.Clear();
    }

    internal static bool IsAvailable(FrameworkElement element)
    {
        for (FrameworkElement ancestor = element; ancestor is not null && ancestor is not TabItem;
             ancestor = ancestor.Parent as FrameworkElement ?? LogicalTreeHelper.GetParent(ancestor) as FrameworkElement)
            if (ancestor.Visibility != Visibility.Visible) return false;
        return true;
    }

    sealed class ResultVisibility : IMultiValueConverter
    {
        internal static readonly ResultVisibility Instance = new();
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
            => values.Any(v => v is Visibility value && value != Visibility.Visible) ? Visibility.Collapsed : Visibility.Visible;
        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
