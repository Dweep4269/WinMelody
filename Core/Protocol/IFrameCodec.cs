using System.Collections.Generic;

namespace BudsTrayApp.Core.Protocol;

/// <summary>
/// Frame codec: converts between command layer (cmd + payload) and wire frame bytes.
/// </summary>
public interface IFrameCodec
{
    byte[] Encode(ushort cmd, byte[] payload);
    bool TryDecode(List<byte> buffer, out PodFrame frame);
}
