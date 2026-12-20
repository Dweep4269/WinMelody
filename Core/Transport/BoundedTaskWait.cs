using System;
using System.Threading.Tasks;

namespace BudsTrayApp.Core.Transport;

/// <summary>
/// Provides caller-controlled hard deadline for asynchronous operations that may ignore cancellation.
/// </summary>
public static class BoundedTaskWait
{
    public static bool Wait<T>(Task<T> task, int timeoutMs, Action cancel, out T? result)
    {
        ArgumentNullException.ThrowIfNull(task);
        ArgumentNullException.ThrowIfNull(cancel);
        if (timeoutMs <= 0) throw new ArgumentOutOfRangeException(nameof(timeoutMs));

        var deadline = Task.Delay(timeoutMs);
        if (ReferenceEquals(Task.WhenAny(task, deadline).GetAwaiter().GetResult(), task))
        {
            result = task.GetAwaiter().GetResult();
            return true;
        }

        cancel();
        task.ContinueWith(
            completed => _ = completed.Exception,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously);
        result = default;
        return false;
    }
}
