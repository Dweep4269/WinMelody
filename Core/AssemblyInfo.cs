using System.Runtime.CompilerServices;

// The offline catalog check harness exercises the internal catalog parser with
// synthetic inputs; the public app surface stays DeviceProfileLoader / DeviceCapabilities.
[assembly: InternalsVisibleTo("CatalogCheck")]
