using System;
using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace SentinelDesktop.DesignSystem.Attached;

/// <summary>
/// Declarative attached behavior for auto-scrolling ListBox items when ItemsSource updates.
/// Eliminates code-behind coupling to concrete LogsViewModel types.
/// </summary>
public static class AutoScrollBehavior
{
    public static readonly AttachedProperty<bool> IsEnabledProperty =
        AvaloniaProperty.RegisterAttached<ListBox, bool>("IsEnabled", typeof(AutoScrollBehavior));

    private static readonly AttachedProperty<INotifyCollectionChanged?> SubscribedCollectionProperty =
        AvaloniaProperty.RegisterAttached<ListBox, INotifyCollectionChanged?>("SubscribedCollection", typeof(AutoScrollBehavior));

    private static readonly AttachedProperty<NotifyCollectionChangedEventHandler?> HandlerProperty =
        AvaloniaProperty.RegisterAttached<ListBox, NotifyCollectionChangedEventHandler?>("Handler", typeof(AutoScrollBehavior));

    static AutoScrollBehavior()
    {
        IsEnabledProperty.Changed.AddClassHandler<ListBox>((listBox, _) => HookListBox(listBox));
        ItemsControl.ItemsSourceProperty.Changed.AddClassHandler<ListBox>((listBox, _) => HookListBox(listBox));
    }

    public static void SetIsEnabled(ListBox element, bool value) => element.SetValue(IsEnabledProperty, value);
    public static bool GetIsEnabled(ListBox element) => element.GetValue(IsEnabledProperty);

    private static void HookListBox(ListBox listBox)
    {
        var oldCollection = listBox.GetValue(SubscribedCollectionProperty);
        var oldHandler = listBox.GetValue(HandlerProperty);
        if (oldCollection != null && oldHandler != null)
        {
            oldCollection.CollectionChanged -= oldHandler;
            listBox.SetValue(SubscribedCollectionProperty, null);
            listBox.SetValue(HandlerProperty, null);
        }

        if (listBox.ItemsSource is INotifyCollectionChanged incc)
        {
            NotifyCollectionChangedEventHandler handler = (_, _) =>
            {
                if (!GetIsEnabled(listBox)) return;
                var count = listBox.ItemCount;
                if (count <= 0) return;

                Dispatcher.UIThread.Post(() =>
                {
                    try
                    {
                        var items = listBox.Items;
                        if (items != null && items.Count > 0)
                        {
                            listBox.ScrollIntoView(items[items.Count - 1]!);
                        }
                    }
                    catch
                    {
                        // Ignore layout timing races during list clears
                    }
                }, DispatcherPriority.Background);
            };

            incc.CollectionChanged += handler;
            listBox.SetValue(SubscribedCollectionProperty, incc);
            listBox.SetValue(HandlerProperty, handler);

            listBox.DetachedFromVisualTree += (_, _) =>
            {
                var c = listBox.GetValue(SubscribedCollectionProperty);
                var h = listBox.GetValue(HandlerProperty);
                if (c != null && h != null)
                {
                    c.CollectionChanged -= h;
                    listBox.SetValue(SubscribedCollectionProperty, null);
                    listBox.SetValue(HandlerProperty, null);
                }
            };
        }
    }
}
