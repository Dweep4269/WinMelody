using System.Collections.Generic;

namespace BudsTrayApp.Core.Protocol;

/// <summary>
/// Wire codec seam: converts command traffic into link frames and parses a receive stream back
/// into command frames. Implemented by the shared OPOv1 link codec used by SPP and GATT.
/// </summary>
public interface IFrameCodec
{
    byte[] Encode(ushort cmd, byte[] payload);
    bool TryDecode(List<byte> buffer, out PodFrame frame);
}
