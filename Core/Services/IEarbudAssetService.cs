using System;
using System.Threading;
using System.Threading.Tasks;

namespace BudsTrayApp.Core.Services;

public interface IEarbudAssetService
{
    string? GetLocalHeroImagePath(string? productId, string? colorId);
    Task<string?> EnsureHeroImageAsync(string? productId, string? colorId, CancellationToken ct = default);
    event Action<string, string, string>? AssetReady;
}
