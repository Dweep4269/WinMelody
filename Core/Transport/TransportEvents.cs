using System;
using BudsTrayApp.Core.Protocol;

namespace BudsTrayApp.Core.Transport;

/// <summary>
/// Raises transport callbacks one subscriber at a time so a throwing consumer cannot break the
/// receive loop or prevent other handlers from running.
/// </summary>
internal static class TransportEvents
{
    public static void RaiseFrame(Action<PodFrame>? handlers, PodFrame frame, string tag)
    {
        if (handlers == null) return;
        foreach (var handler in handlers.GetInvocationList())
        {
            try
            {
                ((Action<PodFrame>)handler)(frame);
            }
            catch (Exception ex)
            {
                Log.Ex(tag, "FrameReceived handler", ex);
            }
        }
    }

    public static void RaiseDisconnected(Action? handlers, string tag)
    {
        if (handlers == null) return;
        foreach (var handler in handlers.GetInvocationList())
        {
            try
            {
                ((Action)handler)();
            }
            catch (Exception ex)
            {
                Log.Ex(tag, "Disconnected handler", ex);
            }
        }
    }
}
