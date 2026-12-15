using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using SentinelDesktop.Facade;
using SentinelDesktop.Models;

namespace SentinelDesktop.DesignSystem.Attached;

/// <summary>
/// Declarative drag-and-drop table reordering behavior targeting IRoutingScreen.
/// Allows any custom theme pack to reuse Routing drag reordering without code-behind duplication.
/// </summary>
public static class TableDragReorderBehavior
{
    private const string DragPayloadKey = "RoutingTableItem";

    public static readonly AttachedProperty<bool> EnableDropHostProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("EnableDropHost", typeof(TableDragReorderBehavior));

    public static readonly AttachedProperty<bool> EnableDragHandleProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("EnableDragHandle", typeof(TableDragReorderBehavior));

    private static readonly AttachedProperty<DragSessionState?> SessionStateProperty =
        AvaloniaProperty.RegisterAttached<Control, DragSessionState?>("SessionState", typeof(TableDragReorderBehavior));

    private sealed class DragSessionState
    {
        public Point StartPoint;
        public RoutingTableItem? DraggedItem;
    }

    static TableDragReorderBehavior()
    {
        EnableDropHostProperty.Changed.AddClassHandler<Control>(OnEnableDropHostChanged);
        EnableDragHandleProperty.Changed.AddClassHandler<Control>(OnEnableDragHandleChanged);
    }

    public static void SetEnableDropHost(Control control, bool value) => control.SetValue(EnableDropHostProperty, value);
    public static bool GetEnableDropHost(Control control) => control.GetValue(EnableDropHostProperty);

    public static void SetEnableDragHandle(Control control, bool value) => control.SetValue(EnableDragHandleProperty, value);
    public static bool GetEnableDragHandle(Control control) => control.GetValue(EnableDragHandleProperty);

    private static void OnEnableDropHostChanged(Control host, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.NewValue is not true) return;

        DragDrop.SetAllowDrop(host, true);
        host.AddHandler(DragDrop.DragOverEvent, (_, args) => OnHostDragOver(host, args));
        host.AddHandler(DragDrop.DragLeaveEvent, (_, _) => ClearAllDragStates(host));
        host.AddHandler(DragDrop.DropEvent, (_, args) => OnHostDrop(host, args));
    }

    private static void OnEnableDragHandleChanged(Control handle, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.NewValue is not true) return;

        var state = new DragSessionState();
        handle.SetValue(SessionStateProperty, state);

        handle.PointerPressed += (_, args) =>
        {
            if (handle.DataContext is RoutingTableItem item)
            {
                state.DraggedItem = item;
                state.StartPoint = args.GetPosition(handle);
            }
        };

        handle.PointerMoved += async (_, args) =>
        {
            if (state.DraggedItem == null) return;
            var current = args.GetPosition(handle);
            if (Math.Abs(current.Y - state.StartPoint.Y) > 5 || Math.Abs(current.X - state.StartPoint.X) > 5)
            {
                var item = state.DraggedItem;
                state.DraggedItem = null;
                item.IsDragging = true;

                var dragData = new DataObject();
                dragData.Set(DragPayloadKey, item);
                try
                {
                    await DragDrop.DoDragDrop(args, dragData, DragDropEffects.Move);
                }
                finally
                {
                    item.IsDragging = false;
                }
            }
        };

        handle.PointerReleased += (_, _) =>
        {
            if (state.DraggedItem != null)
            {
                state.DraggedItem.IsDragging = false;
                state.DraggedItem = null;
            }
        };
    }

    private static void OnHostDragOver(Control host, DragEventArgs e)
    {
        if (!e.Data.Contains(DragPayloadKey))
        {
            e.DragEffects = DragDropEffects.None;
            return;
        }

        e.DragEffects = DragDropEffects.Move;
        var targetItem = ResolveTargetItem(e.Source);
        var sourceItem = e.Data.Get(DragPayloadKey) as RoutingTableItem;

        if (host.DataContext is IRoutingScreen screen)
        {
            foreach (var item in screen.TableRules)
            {
                item.IsDragOver = item == targetItem && targetItem != sourceItem;
            }
        }
    }

    private static void OnHostDrop(Control host, DragEventArgs e)
    {
        ClearAllDragStates(host);
        var targetItem = ResolveTargetItem(e.Source);
        if (targetItem != null &&
            e.Data.Get(DragPayloadKey) is RoutingTableItem sourceItem &&
            sourceItem != targetItem &&
            host.DataContext is IRoutingScreen screen)
        {
            sourceItem.IsDragging = false;
            screen.ReorderTableItems(sourceItem, targetItem);
        }
    }

    private static void ClearAllDragStates(Control host)
    {
        if (host.DataContext is IRoutingScreen screen)
        {
            foreach (var item in screen.TableRules)
            {
                item.IsDragOver = false;
                item.IsDragging = false;
            }
        }
    }

    private static RoutingTableItem? ResolveTargetItem(object? source)
    {
        var current = source as Control;
        while (current != null)
        {
            if (current.DataContext is RoutingTableItem item) return item;
            current = current.Parent as Control;
        }
        return null;
    }
}
