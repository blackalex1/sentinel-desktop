using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace SentinelDesktop.Services;

public class CoreProcessManager
{
    private static readonly Regex AnsiRegex = new(@"\x1B\[[0-9;]*[a-zA-Z]", RegexOptions.Compiled);
    private Process? _coreProcess;
    private volatile bool _isStopping = false;

    public bool IsRunning
    {
        get
        {
            try
            {
                return _coreProcess != null && !_coreProcess.HasExited;
            }
            catch
            {
                return false;
            }
        }
    }

    public int? CurrentProcessId => _coreProcess?.Id;

    public event Action<int?>? ProcessExited;

    private static void ForceKillProcess(Process proc)
    {
        try
        {
            if (!proc.HasExited)
            {
                proc.Kill(true);
            }
        }
        catch
        {
            if (OperatingSystem.IsWindows())
            {
                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = "taskkill",
                        Arguments = $"/F /T /PID {proc.Id}",
                        CreateNoWindow = true,
                        UseShellExecute = false
                    };
                    using var killProc = Process.Start(psi);
                    killProc?.WaitForExit(1000);
                }
                catch { }
            }
        }
    }

    public static void KillExistingCores(int? excludePid = null)
    {
        if (CoreEnvironmentService.IsElevatingHandoff) return;

        foreach (var procName in new[] { "sing-box", "xray", "wxray" })
        {
            try
            {
                foreach (var p in Process.GetProcessesByName(procName))
                {
                    try
                    {
                        if (excludePid.HasValue && p.Id == excludePid.Value) continue;

                        ForceKillProcess(p);
                        p.WaitForExit(1000);
                        p.Dispose();
                    }
                    catch { }
                }
            }
            catch { }
        }
    }

    public (bool success, string? error) Start(
        string coreExe,
        string configPath,
        bool needsElevation,
        string binDir,
        bool isXray = false)
    {
        var args = $"run -c \"{configPath}\"";
        var proc = new Process();
        var workingDir = isXray ? AppDomain.CurrentDomain.BaseDirectory : CoreEnvironmentService.GetSingBoxWorkDirectory();

        if (needsElevation)
        {
            LoggingService.Instance.LogApp(
                $"Запрос прав Администратора (UAC) для создания Wintun TUN-интерфейса: exe='{Path.GetFileName(coreExe)}', workDir='{workingDir}' (потоки stdout/stderr недоступны под runas).",
                "INFO");
            proc.StartInfo = new ProcessStartInfo
            {
                FileName = coreExe,
                Arguments = args,
                UseShellExecute = true,
                Verb = "runas",
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                WorkingDirectory = workingDir
            };
        }
        else
        {
            proc.StartInfo = new ProcessStartInfo
            {
                FileName = coreExe,
                Arguments = args,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                WorkingDirectory = workingDir
            };

            proc.StartInfo.EnvironmentVariables["XRAY_LOCATION_ASSET"] = binDir;
            proc.StartInfo.EnvironmentVariables["V2RAY_LOCATION_ASSET"] = binDir;

            proc.OutputDataReceived += (s, e) =>
            {
                if (!string.IsNullOrWhiteSpace(e.Data))
                {
                    var clean = AnsiRegex.Replace(e.Data, "").Trim();
                    if (!string.IsNullOrEmpty(clean))
                    {
                        LoggingService.Instance.LogCore(clean);
                    }
                }
            };

            proc.ErrorDataReceived += (s, e) =>
            {
                if (!string.IsNullOrWhiteSpace(e.Data))
                {
                    var clean = AnsiRegex.Replace(e.Data, "").Trim();
                    if (!string.IsNullOrEmpty(clean))
                    {
                        LoggingService.Instance.LogCore(clean);
                    }
                }
            };
        }

        proc.EnableRaisingEvents = true;
        proc.Exited += (s, e) =>
        {
            var exitedProc = s as Process ?? proc;
            int? exitCode = null;
            try { exitCode = exitedProc.ExitCode; } catch { }

            // If this is an intentional stop (e.g. from Kill(true) on StopAsync/Restart) or an old replaced process, do not treat as an unexpected crash
            if (_isStopping || (_coreProcess != null && _coreProcess != exitedProc))
            {
                LoggingService.Instance.LogApp("Процесс ядра завершил работу (штатная остановка)");
                return;
            }

            LoggingService.Instance.LogApp($"Процесс ядра завершил работу (Код: {exitCode})", exitCode != 0 ? "WARN" : "INFO");
            if (needsElevation && exitCode.HasValue && exitCode.Value != 0)
            {
                LoggingService.Instance.LogApp(
                    $"Повышенный процесс ядра завершился с кодом {exitCode.Value}. Проверьте валидность running_config.json, права UAC и наличие wintun.dll.",
                    "ERROR");
            }
            ProcessExited?.Invoke(exitCode);
        };

        try
        {
            _isStopping = false;
            proc.Start();
            _coreProcess = proc;
            ChildProcessTracker.Track(proc);

            if (!needsElevation)
            {
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();
            }

            return (true, null);
        }
        catch (System.ComponentModel.Win32Exception winEx) when (winEx.NativeErrorCode == 1223)
        {
            try { proc.Dispose(); } catch { }
            _coreProcess = null;
            LoggingService.Instance.LogApp("[UAC] Пользователь отменил запрос повышения прав (ERROR_CANCELLED, 1223).", "WARN");
            return (false, "⚠️ Запуск отменен: запрос UAC отклонен пользователем.");
        }
        catch (System.ComponentModel.Win32Exception winEx)
        {
            try { proc.Dispose(); } catch { }
            _coreProcess = null;
            LoggingService.Instance.LogApp($"[UAC/Win32] Ошибка запуска '{Path.GetFileName(coreExe)}' (код {winEx.NativeErrorCode}): {winEx.Message}", "ERROR");
            return (false, $"Ошибка запуска ядра (Win32 {winEx.NativeErrorCode}): {winEx.Message}");
        }
        catch (Exception ex)
        {
            try { proc.Dispose(); } catch { }
            _coreProcess = null;
            return (false, $"Ошибка старта процесса ядра: {ex.Message}");
        }
    }

    public async Task StopAsync()
    {
        _isStopping = true;
        if (_coreProcess != null)
        {
            try
            {
                if (!_coreProcess.HasExited)
                {
                    LoggingService.Instance.LogApp("Остановка процесса ядра...");
                    ForceKillProcess(_coreProcess);
                    await Task.Run(() =>
                    {
                        try { _coreProcess?.WaitForExit(1000); } catch { }
                    }).ConfigureAwait(false);
                }
            }
            catch { }
            finally
            {
                try { _coreProcess?.Dispose(); } catch { }
                _coreProcess = null;
            }
        }

        KillExistingCores();
    }

    public void StopSync()
    {
        if (CoreEnvironmentService.IsElevatingHandoff) return;

        _isStopping = true;
        if (_coreProcess != null)
        {
            try
            {
                if (!_coreProcess.HasExited)
                {
                    ForceKillProcess(_coreProcess);
                    _coreProcess.WaitForExit(1000);
                }
            }
            catch { }
            finally
            {
                try { _coreProcess?.Dispose(); } catch { }
                _coreProcess = null;
            }
        }

        KillExistingCores();
    }
}
