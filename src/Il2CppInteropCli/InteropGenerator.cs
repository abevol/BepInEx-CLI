using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Text.RegularExpressions;
using AssetRipper.Primitives;
using AsmResolver.DotNet;
using Cpp2IL.Core;
using Cpp2IL.Core.Api;
using Cpp2IL.Core.InstructionSets;
using Cpp2IL.Core.OutputFormats;
using Cpp2IL.Core.ProcessingLayers;
using Il2CppInterop.Common;
using Il2CppInterop.Generator;
using Il2CppInterop.Generator.Runners;
using LibCpp2IL;
using Microsoft.Extensions.Logging;

namespace Il2CppInteropCli;

/// <summary>
/// Interop Assembly 生成器 — 核心生成逻辑
/// 流程: 下载 Unity 基础库 → Cpp2IL 生成 dummy assemblies → Il2CppInterop 生成最终 interop assemblies
/// </summary>
public class InteropGenerator
{
    private readonly CliOptions _options;
    private readonly string _metadataPath;
    private readonly string _gameAssemblyPath;
    private readonly string _unityLibsDir;
    private readonly ILogger _logger;

    public InteropGenerator(CliOptions options)
    {
        _options = options;
        _metadataPath = options.GetMetadataPath();
        _gameAssemblyPath = options.GetGameAssemblyPath();
        _unityLibsDir = options.UnityLibsDir ?? Path.Combine(options.OutputDir, "unity-libs");

        // 使用 MS LoggerFactory 创建日志器
        var loggerFactory = Microsoft.Extensions.Logging.LoggerFactory.Create(builder =>
        {
            builder.SetMinimumLevel(options.Verbose ? LogLevel.Trace : LogLevel.Information);
            builder.AddSimpleConsole(c =>
            {
                c.SingleLine = true;
                c.TimestampFormat = "[HH:mm:ss] ";
            });
        });
        _logger = loggerFactory.CreateLogger("InteropGen");
    }

    /// <summary>
    /// 执行完整的 interop assembly 生成流程
    /// </summary>
    public void Run()
    {
        try
        {
            RegisterInstructionSets();

            Directory.CreateDirectory(_options.OutputDir);

            PrepareUnityBaseLibraries();

            _logger.LogInformation("运行 Cpp2IL 生成 dummy assemblies...");
            var stopwatch = Stopwatch.StartNew();
            var dummyAssemblies = RunCpp2Il();
            stopwatch.Stop();
            _logger.LogInformation("Cpp2IL 完成，耗时 {Elapsed}，生成了 {Count} 个 assemblies",
                stopwatch.Elapsed, dummyAssemblies.Count);

            if (_options.DumpDummy)
            {
                var dummyPath = Path.Combine(_options.OutputDir, "..", "dummy");
                Directory.CreateDirectory(dummyPath);
                foreach (var asm in dummyAssemblies)
                {
                    var path = Path.Combine(dummyPath, $"{asm.Name}.dll");
                    try { asm.Write(path); } catch { }
                }
                _logger.LogInformation("Cpp2IL dummy assemblies 已保存到 {Path}", Path.GetFullPath(dummyPath));
            }

            _logger.LogInformation("运行 Il2CppInterop 生成 interop assemblies...");
            stopwatch.Restart();
            RunIl2CppInteropGenerator(dummyAssemblies);
            stopwatch.Stop();
            _logger.LogInformation("Il2CppInterop 完成，耗时 {Elapsed}", stopwatch.Elapsed);

            _logger.LogInformation("Interop assemblies 已输出到 {Path}", Path.GetFullPath(_options.OutputDir));
            _logger.LogInformation("完成！");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "生成失败");
            throw;
        }
    }

    /// <summary>
    /// 注册 Cpp2IL 指令集和二进制支持（必须在任何 Cpp2IL 调用之前执行）
    /// </summary>
    private static void RegisterInstructionSets()
    {
        InstructionSetRegistry.RegisterInstructionSet<X86InstructionSet>(DefaultInstructionSets.X86_32);
        InstructionSetRegistry.RegisterInstructionSet<X86InstructionSet>(DefaultInstructionSets.X86_64);
        LibCpp2IlBinaryRegistry.RegisterBuiltInBinarySupport();
    }

    /// <summary>
    /// 下载或使用本地 Unity 基础库
    /// </summary>
    private void PrepareUnityBaseLibraries()
    {
        // 如果用户指定了本地 unity-libs 目录，检查是否存在
        if (_options.UnityLibsDir != null)
        {
            if (Directory.Exists(_options.UnityLibsDir))
            {
                _logger.LogInformation("使用本地 Unity 基础库: {Path}", _options.UnityLibsDir);
                return;
            }
            _logger.LogWarning("指定的本地 unity-libs 目录不存在: {Path}", _options.UnityLibsDir);
        }

        // 禁止下载
        if (_options.NoDownload)
        {
            if (Directory.Exists(_unityLibsDir) && Directory.EnumerateFiles(_unityLibsDir, "*.dll").Any())
            {
                _logger.LogInformation("使用已有的 Unity 基础库: {Path}", _unityLibsDir);
                return;
            }
            _logger.LogWarning("--no-download 已设置且无本地 unity-libs，跳过 Unity 基础库准备");
            return;
        }

        // 检测 Unity 版本以构建 URL
        var unityVersion = UnityVersionDetector.Detect(_options.GameDataPath, _options.GetUnityPlayerPath());
        var versionStr = $"{unityVersion.Major}.{unityVersion.Minor}.{unityVersion.Build}";
        var url = _options.UnityLibsUrl.Replace("{VERSION}", versionStr);

        var zipFileName = Path.GetFileName(new Uri(url).AbsolutePath);
        var zipPath = Path.Combine(_unityLibsDir, zipFileName);

        // 如果 zip 已存在则跳过下载
        if (!File.Exists(zipPath))
        {
            _logger.LogInformation("下载 Unity 基础库: {Url}", url);
            DownloadFile(url, zipPath);
        }

        // 解压
        Directory.CreateDirectory(_unityLibsDir);
        _logger.LogInformation("解压 Unity 基础库从 {ZipPath}", zipPath);

        // 清理旧 dll
        foreach (var dll in Directory.EnumerateFiles(_unityLibsDir, "*.dll"))
            File.Delete(dll);

        using var readStream = File.OpenRead(zipPath);
        using var zipArchive = new ZipArchive(readStream, ZipArchiveMode.Read);

        foreach (var entry in zipArchive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name)) continue; // 跳过目录
            var destPath = Path.Combine(_unityLibsDir, entry.Name);
            entry.ExtractToFile(destPath, overwrite: true);
        }

        _logger.LogInformation("Unity 基础库已准备就绪: {Path}", _unityLibsDir);
    }

    private static void DownloadFile(string url, string destPath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
        using var client = new HttpClient();
        using var response = client.GetAsync(url).GetAwaiter().GetResult();
        response.EnsureSuccessStatusCode();

        using var stream = response.Content.ReadAsStream();
        using var fileStream = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None);
        stream.CopyTo(fileStream);
    }

    /// <summary>
    /// 运行 Cpp2IL 从 IL2CPP 二进制生成 dummy assemblies
    /// 返回 AsmResolver 格式的 AssemblyDefinition 列表
    /// </summary>
    private List<AssemblyDefinition> RunCpp2Il()
    {
        // 检测 Unity 版本
        var unityVersion = UnityVersionDetector.Detect(_options.GameDataPath, _options.GetUnityPlayerPath());

        // 挂接 Cpp2IL 日志
        Cpp2IL.Core.Logging.Logger.VerboseLog += (msg, src) =>
            _logger.LogDebug("[Cpp2IL/{Source}] {Message}", src, msg.Trim());
        Cpp2IL.Core.Logging.Logger.InfoLog += (msg, src) =>
            _logger.LogInformation("[Cpp2IL/{Source}] {Message}", src, msg.Trim());
        Cpp2IL.Core.Logging.Logger.WarningLog += (msg, src) =>
            _logger.LogWarning("[Cpp2IL/{Source}] {Message}", src, msg.Trim());
        Cpp2IL.Core.Logging.Logger.ErrorLog += (msg, src) =>
            _logger.LogError("[Cpp2IL/{Source}] {Message}", src, msg.Trim());

        _logger.LogInformation("初始化 LibCpp2IL...");
        _logger.LogInformation("  GameAssembly: {Path}", _gameAssemblyPath);
        _logger.LogInformation("  Metadata: {Path}", _metadataPath);
        _logger.LogInformation("  Unity Version: {Version}", unityVersion);

        Cpp2IlApi.InitializeLibCpp2Il(_gameAssemblyPath, _metadataPath, unityVersion, false);

        // 运行处理层
        var processingLayers = new List<Cpp2IlProcessingLayer>
        {
            new AttributeInjectorProcessingLayer()
        };

        foreach (var layer in processingLayers)
            layer.PreProcess(Cpp2IlApi.CurrentAppContext!, processingLayers);

        foreach (var layer in processingLayers)
            layer.Process(Cpp2IlApi.CurrentAppContext!);

        // 构建 assemblies（AsmResolver 格式）
        var assemblies = new AsmResolverDllOutputFormatDefault()
            .BuildAssemblies(Cpp2IlApi.CurrentAppContext!);

        // 清理
        LibCpp2IlMain.Reset();
        Cpp2IlApi.CurrentAppContext = null;

        return assemblies;
    }

    /// <summary>
    /// 运行 Il2CppInterop Generator 从 dummy assemblies 生成最终 interop assemblies
    /// </summary>
    private void RunIl2CppInteropGenerator(List<AssemblyDefinition> sourceAssemblies)
    {
        var unityLibsDir = Directory.Exists(_unityLibsDir) ? _unityLibsDir : null;

        var opts = new GeneratorOptions
        {
            Source = sourceAssemblies,
            OutputDir = _options.OutputDir,
            UnityBaseLibsDir = unityLibsDir,
            GameAssemblyPath = _options.ScanMethodRefs ? _gameAssemblyPath : null,
            ObfuscatedNamesRegex = !string.IsNullOrEmpty(_options.DeobfuscationRegex)
                ? new Regex(_options.DeobfuscationRegex)
                : null,
            Parallel = true,
        };

        _logger.LogInformation("GeneratorOptions:");
        _logger.LogInformation("  OutputDir: {Path}", _options.OutputDir);
        _logger.LogInformation("  UnityBaseLibsDir: {Path}", unityLibsDir ?? "(无)");
        _logger.LogInformation("  GameAssemblyPath: {Path}", _options.ScanMethodRefs ? _gameAssemblyPath : "(不扫描 xref)");
        _logger.LogInformation("  ObfuscatedNamesRegex: {Regex}",
            string.IsNullOrEmpty(_options.DeobfuscationRegex) ? "(无)" : _options.DeobfuscationRegex);

        Il2CppInteropGenerator.Create(opts)
            .AddLogger(_logger)
            .AddInteropAssemblyGenerator()
            .Run();
    }
}
