using System.Text;
using AssetRipper.Primitives;

namespace Il2CppInteropCli;

/// <summary>
/// Unity 版本检测器 — 从游戏数据文件检测 Unity 引擎版本
/// </summary>
internal static class UnityVersionDetector
{
    /// <summary>
    /// 从 GameDataPath 检测 Unity 版本
    /// </summary>
    /// <param name="gameDataPath">{GameModule}_Data 目录路径</param>
    /// <param name="unityPlayerPath">UnityPlayer 文件路径（可选，Windows 上用于回退检测）</param>
    /// <returns>检测到的 Unity 版本</returns>
    public static UnityVersion Detect(string gameDataPath, string? unityPlayerPath = null)
    {
        // 方法 1: 通过 Cpp2IL 的 API 检测
        try
        {
            var version = Cpp2IL.Core.Cpp2IlApi.DetermineUnityVersion(unityPlayerPath, gameDataPath);
            if (version.Major > 0)
            {
                Console.WriteLine($"[INFO] 检测到 Unity 版本: {version} (via Cpp2IL API)");
                return version;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[DEBUG] Cpp2IL 版本检测失败: {ex.Message}");
        }

        // 方法 2: 从 globalgamemanagers 文件手动读取
        var versionFromGgm = TryReadFromGlobalGameManagers(gameDataPath);
        if (versionFromGgm != null)
        {
            Console.WriteLine($"[INFO] 检测到 Unity 版本: {versionFromGgm} (via globalgamemanagers)");
            return versionFromGgm.Value;
        }

        // 方法 3: 从 data.unity3d 文件读取
        var versionFromData = TryReadFromDataUnity3d(gameDataPath);
        if (versionFromData != null)
        {
            Console.WriteLine($"[INFO] 检测到 Unity 版本: {versionFromData} (via data.unity3d)");
            return versionFromData.Value;
        }

        // 方法 4: 从 mainData 文件读取
        var versionFromMain = TryReadFromMainData(gameDataPath);
        if (versionFromMain != null)
        {
            Console.WriteLine($"[INFO] 检测到 Unity 版本: {versionFromMain} (via mainData)");
            return versionFromMain.Value;
        }

        // 方法 5: 从 PE 文件版本信息读取（仅适用于 .dll/.exe 格式）
        if (unityPlayerPath != null &&
            (unityPlayerPath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ||
             unityPlayerPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                var fileVersion = System.Diagnostics.FileVersionInfo.GetVersionInfo(unityPlayerPath);
                if (!string.IsNullOrEmpty(fileVersion.FileVersion))
                {
                    var parts = fileVersion.FileVersion.Split('.');
                    if (parts.Length >= 3 &&
                        ushort.TryParse(parts[0], out var major) &&
                        ushort.TryParse(parts[1], out var minor) &&
                        ushort.TryParse(parts[2], out var build))
                    {
                        var version = new UnityVersion(major, minor, build);
                        Console.WriteLine($"[INFO] 检测到 Unity 版本: {version} (via file version)");
                        return version;
                    }
                }
            }
            catch { /* ignore */ }
        }

        throw new InvalidOperationException(
            "无法自动检测 Unity 版本。请检查游戏目录是否正确，或手动指定 Unity 版本。\n" +
            $"GameDataPath: {gameDataPath}");
    }

    private static UnityVersion? TryReadFromGlobalGameManagers(string gameDataPath)
    {
        var path = Path.Combine(gameDataPath, "globalgamemanagers");
        return TryReadVersionFromFile(path, new[] { 0x14, 0x30 });
    }

    private static UnityVersion? TryReadFromDataUnity3d(string gameDataPath)
    {
        var path = Path.Combine(gameDataPath, "data.unity3d");
        return TryReadVersionFromFile(path, new[] { 0x12 });
    }

    private static UnityVersion? TryReadFromMainData(string gameDataPath)
    {
        var path = Path.Combine(gameDataPath, "mainData");
        return TryReadVersionFromFile(path, new[] { 0x14 });
    }

    /// <summary>
    /// 从二进制文件的指定偏移量读取 Unity 版本字符串
    /// Unity 将版本号以 null-terminated 字符串形式存储在文件头部的特定偏移处
    /// </summary>
    private static UnityVersion? TryReadVersionFromFile(string filePath, int[] offsets)
    {
        if (!File.Exists(filePath))
            return null;

        try
        {
            using var fs = File.OpenRead(filePath);
            foreach (var offset in offsets)
            {
                if (fs.Length <= offset)
                    continue;

                fs.Position = offset;
                var sb = new StringBuilder();

                int b;
                while ((b = fs.ReadByte()) > 0 && sb.Length < 32) // 最多 32 个字符
                    sb.Append((char)b);

                var versionStr = sb.ToString();
                if (string.IsNullOrEmpty(versionStr) || versionStr.Length < 3)
                    continue;

                try
                {
                    return UnityVersion.Parse(versionStr);
                }
                catch
                {
                    // 继续下一个偏移量
                }
            }
        }
        catch
        {
            // 文件读取失败，跳过
        }

        return null;
    }
}
