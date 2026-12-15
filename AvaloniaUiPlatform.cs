using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using SentinelDesktop.Facade;

namespace SentinelDesktop;

public sealed class AvaloniaUiDispatcher : IUiDispatcher
{
    public void Post(Action action) => Dispatcher.UIThread.Post(action);

    public Task InvokeAsync(Action action) => Dispatcher.UIThread.InvokeAsync(action).GetTask();
}

public sealed class AvaloniaUiHost : IUiHost
{
    private readonly Action? _shutdownHandler;

    public AvaloniaUiHost(Action? shutdownHandler = null)
    {
        _shutdownHandler = shutdownHandler;
    }

    public async Task SetClipboardTextAsync(string text)
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop &&
            desktop.MainWindow?.Clipboard != null)
        {
            await desktop.MainWindow.Clipboard.SetTextAsync(text);
        }
    }

    public async Task<string?> GetClipboardTextAsync()
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop &&
            desktop.MainWindow?.Clipboard != null)
        {
            return await desktop.MainWindow.Clipboard.GetTextAsync();
        }
        return null;
    }

    public void RequestShutdown(int exitCode = 0)
    {
        if (_shutdownHandler != null)
        {
            _shutdownHandler();
            return;
        }

        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            Dispatcher.UIThread.Post(() => desktop.Shutdown(exitCode));
        }
        else
        {
            Environment.Exit(exitCode);
        }
    }
}
