using System.IO;
using System.Security;

namespace UsageWidget;

public partial class MainWindow
{
    private const string TrayIconVisibilityFailure = "표시 상태를 바꾸지 못했습니다. 작업 표시줄 아이콘 설정에서 변경할 수 있어요.";
    private bool? _trayIconAlwaysVisible;
    private bool _savingTrayIconVisibility;
    private string? _trayIconVisibilityMessage;

    private object TrayIconVisibilityState => new
    {
        supported = !_testMode && WindowsTrayIconVisibility.ExecutablePath is not null,
        visible = _trayIconAlwaysVisible,
        saving = _savingTrayIconVisibility,
        message = _trayIconVisibilityMessage
    };

    private void RefreshTrayIconVisibility()
    {
        if (_testMode || _savingTrayIconVisibility || WindowsTrayIconVisibility.ExecutablePath is not { } executable) return;
        try
        {
            _trayIconAlwaysVisible = WindowsTrayIconVisibility.ReadOrSet(executable);
            if (_trayIconAlwaysVisible.HasValue) _trayIconVisibilityMessage = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            _trayIconAlwaysVisible = null;
            WidgetStorage.Log("Could not read the Windows tray icon visibility setting", ex);
        }
        Publish();
    }

    private async Task SetTrayIconVisibilityAsync(bool visible)
    {
        if (_testMode || _savingTrayIconVisibility || _tray?.Visible != true
            || WindowsTrayIconVisibility.ExecutablePath is not { } executable) return;

        _savingTrayIconVisibility = true;
        _trayIconVisibilityMessage = null;
        Publish();
        try
        {
            // Explorer may still be registering the icon on the first opening.
            for (var attempt = 0; attempt < 6; attempt++)
            {
                if (attempt > 0) await Task.Delay(150, _lifetime.Token);
                var saved = WindowsTrayIconVisibility.ReadOrSet(executable, visible);
                if (!saved.HasValue) continue;
                _trayIconAlwaysVisible = saved.Value;
                if (saved.Value == visible) return;
                break;
            }
            _trayIconVisibilityMessage = TrayIconVisibilityFailure;
        }
        catch (OperationCanceledException) when (_closed) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            _trayIconVisibilityMessage = TrayIconVisibilityFailure;
            WidgetStorage.Log("Could not set Windows tray icon visibility", ex);
        }
        finally
        {
            _savingTrayIconVisibility = false;
            Publish();
        }
    }
}
