using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace BudsTrayApp.Core.Services;

public class EarbudAssetService : IEarbudAssetService
{
    private const string SecretKey = "&*%earphone-OP9U3544**%$";
    private const string AppVersionCode = "116009000";
    private static readonly string[] Regions = ["in", "eu", "us", "sg"];

    private readonly HttpClient _httpClient;
    private readonly string _baseCacheDir;
    private readonly ConcurrentDictionary<string, Task<string?>> _inFlightTasks = new(StringComparer.OrdinalIgnoreCase);

    public event Action<string, string, string>? AssetReady;

    public EarbudAssetService() : this(new HttpClient { Timeout = TimeSpan.FromSeconds(15) })
    {
    }

    public EarbudAssetService(HttpClient httpClient)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _baseCacheDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WinMelody",
            "Assets"
        );
        Directory.CreateDirectory(_baseCacheDir);
    }

    public string? GetLocalHeroImagePath(string? productId, string? colorId)
    {
        if (string.IsNullOrWhiteSpace(productId)) return null;
        colorId = string.IsNullOrWhiteSpace(colorId) ? "3" : colorId;

        var dirs = new[]
        {
            Path.Combine(_baseCacheDir, $"{productId}_{colorId}"),
            Path.Combine(_baseCacheDir, $"control_{productId}_{colorId}"),
            Path.Combine(_baseCacheDir, $"popup_{productId}_{colorId}")
        };

        foreach (var dir in dirs)
        {
            if (!Directory.Exists(dir)) continue;

            var candidates = new[]
            {
                Path.Combine(dir, "res", "image", "img_detail.png"),
                Path.Combine(dir, "res", "image", "img_capsule.png"),
                Path.Combine(dir, "res", "image", "img_box.png"),
                Path.Combine(dir, "img_detail.png"),
                Path.Combine(dir, "img_capsule.png"),
                Path.Combine(dir, "img_box.png"),
                Path.Combine(dir, "res", "image", "connected_buds.png"),
                Path.Combine(dir, "connected_buds.png")
            };

            foreach (var candidate in candidates)
            {
                if (File.Exists(candidate))
                    return candidate;
            }

            try
            {
                var allPngs = Directory.GetFiles(dir, "*.png", SearchOption.AllDirectories);
                if (allPngs.Length > 0) return allPngs[0];
            }
            catch { }
        }

        return null;
    }

    public async Task<string?> EnsureHeroImageAsync(string? productId, string? colorId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(productId)) return null;
        colorId = string.IsNullOrWhiteSpace(colorId) ? "3" : colorId;

        var existing = GetLocalHeroImagePath(productId, colorId);
        if (existing != null) return existing;

        var key = $"{productId}_{colorId}";
        return await _inFlightTasks.GetOrAdd(key, _ => FetchAndExtractAsync(productId, colorId, ct));
    }

    private async Task<string?> FetchAndExtractAsync(string productId, string colorId, CancellationToken ct)
    {
        try
        {
            Log.D("ASSET", $"Fetching official HeyMelody assets for PID={productId}, Color={colorId}");
            var targetDir = Path.Combine(_baseCacheDir, $"{productId}_{colorId}");
            Directory.CreateDirectory(targetDir);

            string? downloadUrl = null;
            string? expectedSha256 = null;

            foreach (var region in Regions)
            {
                if (ct.IsCancellationRequested) break;
                try
                {
                    var result = await QueryResourceUrlAsync(region, productId, colorId, ct);
                    if (result.HasValue && !string.IsNullOrEmpty(result.Value.Url))
                    {
                        downloadUrl = result.Value.Url;
                        expectedSha256 = result.Value.Sha256;
                        Log.D("ASSET", $"Found asset URL via region '{region}': {downloadUrl}");
                        break;
                    }
                }
                catch (Exception ex)
                {
                    Log.D("ASSET", $"Region '{region}' failed for PID={productId}: {ex.Message}");
                }
            }

            if (string.IsNullOrEmpty(downloadUrl))
            {
                Log.D("ASSET", $"No asset URL found on any HeyMelody CDN region for PID={productId}");
                return null;
            }

            var tempZip = Path.Combine(Path.GetTempPath(), $"winmelody_{productId}_{colorId}_{Guid.NewGuid():N}.zip");
            try
            {
                using (var response = await _httpClient.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead, ct))
                {
                    response.EnsureSuccessStatusCode();
                    using (var fs = new FileStream(tempZip, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        await response.Content.CopyToAsync(fs, ct);
                    }
                }

                if (!string.IsNullOrEmpty(expectedSha256))
                {
                    using var sha = SHA256.Create();
                    using var fs = File.OpenRead(tempZip);
                    var hashBytes = sha.ComputeHash(fs);
                    var actualHash = Convert.ToHexString(hashBytes).ToLowerInvariant();
                    if (!actualHash.Equals(expectedSha256, StringComparison.OrdinalIgnoreCase))
                    {
                        Log.D("ASSET", $"Checksum mismatch! Expected {expectedSha256}, got {actualHash}");
                    }
                }

                ZipFile.ExtractToDirectory(tempZip, targetDir, overwriteFiles: true);
                Log.D("ASSET", $"Extracted package to {targetDir}");

                var heroPath = GetLocalHeroImagePath(productId, colorId);
                if (heroPath != null)
                {
                    Log.D("ASSET", $"Hero image ready: {heroPath}");
                    AssetReady?.Invoke(productId, colorId, heroPath);
                    return heroPath;
                }
            }
            finally
            {
                if (File.Exists(tempZip))
                {
                    try { File.Delete(tempZip); } catch { }
                }
            }
        }
        catch (Exception ex)
        {
            Log.Ex("ASSET", $"FetchAndExtractAsync failed for {productId}_{colorId}", ex);
        }
        finally
        {
            _inFlightTasks.TryRemove($"{productId}_{colorId}", out _);
        }

        return null;
    }

    private async Task<(string? Url, string? Sha256)?> QueryResourceUrlAsync(
        string region, string productId, string colorId, CancellationToken ct)
    {
        var baseUrl = $"https://iot-earbuds-{region}.allawnos.com/v1/earphone/resource/control";
        var bodyObj = new
        {
            platform = "android",
            channel = "1",
            versionCode = AppVersionCode,
            productId = productId,
            language = "en",
            color = colorId
        };

        var jsonStr = JsonSerializer.Serialize(bodyObj);
        var jsonBytes = Encoding.UTF8.GetBytes(jsonStr);

        var ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
        var nonce = Guid.NewGuid().ToString();

        using var hmac = new HMACSHA1(Encoding.UTF8.GetBytes(SecretKey));
        var hash = hmac.ComputeHash(jsonBytes);
        var sign = Convert.ToHexString(hash).ToLowerInvariant();

        using var req = new HttpRequestMessage(HttpMethod.Post, baseUrl)
        {
            Content = new ByteArrayContent(jsonBytes)
        };
        req.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");

        req.Headers.Add("platform", "android");
        req.Headers.Add("channel", "1");
        req.Headers.Add("versionCode", AppVersionCode);
        req.Headers.Add("appid", "earphone");
        req.Headers.Add("ts", ts);
        req.Headers.Add("nonce", nonce);
        req.Headers.Add("sv", "v1");
        req.Headers.Add("sign", sign);
        req.Headers.Add("User-Agent", "okhttp/4.11.0");

        using var resp = await _httpClient.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;

        var respStr = await resp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(respStr);
        var root = doc.RootElement;

        if (root.TryGetProperty("code", out var code) && code.GetInt32() == 0 &&
            root.TryGetProperty("data", out var data))
        {
            string? url = null;
            if (data.TryGetProperty("cartoonUrl", out var cu) && cu.ValueKind == JsonValueKind.String)
                url = cu.GetString();
            else if (data.TryGetProperty("url", out var u) && u.ValueKind == JsonValueKind.String)
                url = u.GetString();
            else if (data.TryGetProperty("resourceUrl", out var ru) && ru.ValueKind == JsonValueKind.String)
                url = ru.GetString();

            string? sha256 = null;
            if (data.TryGetProperty("sha256", out var sh) && sh.ValueKind == JsonValueKind.String)
                sha256 = sh.GetString();

            return (url, sha256);
        }

        return null;
    }
}
