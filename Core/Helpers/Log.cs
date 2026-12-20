using System;
using System.IO;
using System.Text;

namespace BudsTrayApp.Core;

/// <summary>
/// Diagnostic logger: writes to Trace, Console stderr, and %APPDATA%\WinMelody\app.log.
/// </summary>
public static class Log
{
    private static readonly string? LogDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WinMelody");
    private static readonly string? LogPath = LogDir != null ? Path.Combine(LogDir, "app.log") : null;
    private static readonly object _lock = new();

    static Log()
    {
        try
        {
            Console.OutputEncoding = Encoding.UTF8;
        }
        catch { }
    }

    public static void D(string tag, string message)
    {
        var line = $"{DateTime.Now:HH:mm:ss.fff} [{tag}] {message}";
        Write(line);
    }

    public static void Result(string tag, string operation, bool ok, string? detail = null)
    {
        var status = ok ? "OK" : "FAIL";
        var tail = string.IsNullOrEmpty(detail) ? "" : " — " + detail;
        D(tag, $"{operation}: {status}{tail}");
    }

    public static void Ex(string tag, string context, Exception ex)
    {
        D(tag, $"{context} EXCEPTION: {DescribeException(ex)}");
    }

    public static string DescribeException(Exception ex)
    {
        var sb = new StringBuilder();
        AppendException(sb, ex, depth: 0);
        return sb.ToString();
    }

    private static void AppendException(StringBuilder sb, Exception ex, int depth)
    {
        if (ex is AggregateException agg)
        {
            var flat = agg.Flatten();
            if (flat.InnerExceptions.Count == 1)
            {
                AppendException(sb, flat.InnerExceptions[0], depth);
                return;
            }
            sb.Append("AggregateException[").Append(flat.InnerExceptions.Count).Append("]{ ");
            for (int i = 0; i < flat.InnerExceptions.Count; i++)
            {
                if (i > 0) sb.Append(" | ");
                AppendException(sb, flat.InnerExceptions[i], depth);
            }
            sb.Append(" }");
            return;
        }

        sb.Append(ex.GetType().Name);

        int hr = ex.HResult;
        if (hr != 0)
        {
            sb.Append("(HRESULT=0x").Append(hr.ToString("X8"));
            var decoded = DescribeHResult(hr);
            if (decoded != null) sb.Append(", ").Append(decoded);
            sb.Append(')');
        }

        if (!string.IsNullOrEmpty(ex.Message))
            sb.Append(": ").Append(ex.Message.Replace("\r", " ").Replace("\n", " ").Trim());

        if (ex.InnerException != null && depth < 6)
        {
            sb.Append("  <- ");
            AppendException(sb, ex.InnerException, depth + 1);
        }
    }

    public static string? DescribeHResult(int hr)
    {
        if ((hr & 0xFFFF0000) == unchecked((int)0x80070000))
        {
            int win32 = hr & 0xFFFF;
            var name = DescribeWsaOrWin32(win32);
            return name != null ? $"Win32={win32}({name})" : $"Win32={win32}";
        }

        return hr switch
        {
            unchecked((int)0x8000000E) => "E_ILLEGAL_METHOD_CALL(Illegal/disposed state)",
            unchecked((int)0x80004004) => "E_ABORT(Operation aborted)",
            unchecked((int)0x8001010E) => "RPC_E_WRONG_THREAD(Cross-thread STA access)",
            unchecked((int)0x800710DF) => "ERROR_DEVICE_NOT_AVAILABLE(Device not available/ready)",
            unchecked((int)0x8007048F) => "ERROR_DEVICE_NOT_CONNECTED(Device not connected)",
            _ => null
        };
    }

    public static string? DescribeWsaOrWin32(int code) => code switch
    {
        10013 => "WSAEACCES (Permission denied / device in use)",
        10035 => "WSAEWOULDBLOCK",
        10036 => "WSAEINPROGRESS",
        10037 => "WSAEALREADY",
        10038 => "WSAENOTSOCK",
        10047 => "WSAEAFNOSUPPORT",
        10048 => "WSAEADDRINUSE (Address already in use / port conflict)",
        10049 => "WSAEADDRNOTAVAIL",
        10050 => "WSAENETDOWN",
        10051 => "WSAENETUNREACH",
        10053 => "WSAECONNABORTED (Connection aborted)",
        10054 => "WSAECONNRESET (Connection reset by peer)",
        10057 => "WSAENOTCONN",
        10060 => "WSAETIMEDOUT (Connection timed out)",
        10061 => "WSAECONNREFUSED (Connection refused)",
        10064 => "WSAEHOSTDOWN",
        10065 => "WSAEHOSTUNREACH (Host unreachable / out of range)",
        10024 => "WSAEMFILE",
        10022 => "WSAEINVAL",
        _ => null
    };

    private static void Write(string line)
    {
        System.Diagnostics.Trace.WriteLine(line);
        Console.Error.WriteLine(line);
        try
        {
            if (LogDir == null || LogPath == null) return;
            lock (_lock)
            {
                if (!Directory.Exists(LogDir)) Directory.CreateDirectory(LogDir);
                File.AppendAllText(LogPath, line + "\n");
            }
        }
        catch { }
    }
}
