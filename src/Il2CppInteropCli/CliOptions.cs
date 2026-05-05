namespace Il2CppInteropCli;

/// <summary>游戏发行平台类型</summary>
public enum GamePlatformType
{
    Unknown,
    Windows,
    Linux
}

/// <summary>
/// 命令行参数配置
/// </summary>
public class CliOptions
{
    /// <summary>游戏根目录（包含游戏可执行文件的目录）</summary>
    public string GamePath { get; set; } = string.Empty;

    /// <summary>游戏模块名（用于构建 _Data 目录路径）</summary>
    public string GameModule { get; set; } = string.Empty;

    /// <summary>global-metadata.dat 文件路径</summary>
    public string? MetadataPath { get; set; }

    /// <summary>GameAssembly 文件路径（GameAssembly.dll / GameAssembly.so）</summary>
    public string? GameAssemblyPath { get; set; }

    /// <summary>Unity 基础库下载 URL（含 {VERSION} 模板）</summary>
    public string UnityLibsUrl { get; set; } = "https://unity.bepinex.dev/libraries/{VERSION}.zip";

    /// <summary>本地 unity-libs 目录路径（设置后跳过下载）</summary>
    public string? UnityLibsDir { get; set; }

    /// <summary>输出目录</summary>
    public string OutputDir { get; set; } = "./interop";

    /// <summary>是否保存 Cpp2IL dummy assemblies 到磁盘</summary>
    public bool DumpDummy { get; set; }

    /// <summary>是否扫描方法 xref（需要 GameAssembly）</summary>
    public bool ScanMethodRefs { get; set; }

    /// <summary>反混淆正则表达式</summary>
    public string? DeobfuscationRegex { get; set; }

    /// <summary>禁止下载 Unity 基础库</summary>
    public bool NoDownload { get; set; }

    /// <summary>详细日志输出</summary>
    public bool Verbose { get; set; }

    /// <summary>获取 GameDataPath（{GameModule}_Data 目录）</summary>
    public string GameDataPath =>
        Path.Combine(GamePath, $"{GameModule}_Data");

    /// <summary>获取默认的 Metadata 路径</summary>
    public string GetMetadataPath() =>
        MetadataPath ?? Path.Combine(GameDataPath, "il2cpp_data", "Metadata", "global-metadata.dat");

    /// <summary>获取游戏的发行平台（通过检测游戏目录中的文件）。Windows 游戏有 .dll/.exe，Linux 游戏有 .so</summary>
    public GamePlatformType GamePlatform { get; private set; } = GamePlatformType.Unknown;

    /// <summary>获取默认的 GameAssembly 路径</summary>
    public string GetGameAssemblyPath() =>
        GameAssemblyPath ?? Path.Combine(GamePath, DefaultGameAssemblyFileName);

    private string DefaultGameAssemblyFileName =>
        GamePlatform == GamePlatformType.Linux ? "GameAssembly.so" : "GameAssembly.dll";

    private string DefaultUnityPlayerFileName =>
        GamePlatform == GamePlatformType.Linux ? "UnityPlayer.so" : "UnityPlayer.dll";

    /// <summary>获取 UnityPlayer 路径（用于版本检测）</summary>
    public string GetUnityPlayerPath() =>
        Path.Combine(GamePath, DefaultUnityPlayerFileName);

    /// <summary>
    /// 从命令行参数解析配置
    /// </summary>
    public static CliOptions Parse(string[] args)
    {
        var opts = new CliOptions();

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--game-path":
                case "-g":
                    opts.GamePath = args[++i];
                    break;
                case "--game-module":
                case "-m":
                    opts.GameModule = args[++i];
                    break;
                case "--metadata-path":
                case "-d":
                    opts.MetadataPath = args[++i];
                    break;
                case "--game-assembly":
                case "-a":
                    opts.GameAssemblyPath = args[++i];
                    break;
                case "--unity-libs-url":
                case "-u":
                    opts.UnityLibsUrl = args[++i];
                    break;
                case "--unity-libs-dir":
                case "-l":
                    opts.UnityLibsDir = args[++i];
                    break;
                case "--output-dir":
                case "-o":
                    opts.OutputDir = args[++i];
                    break;
                case "--dump-dummy":
                    opts.DumpDummy = true;
                    break;
                case "--scan-method-refs":
                case "-x":
                    opts.ScanMethodRefs = true;
                    break;
                case "--deobfuscation-regex":
                case "-r":
                    opts.DeobfuscationRegex = args[++i];
                    break;
                case "--no-download":
                case "-n":
                    opts.NoDownload = true;
                    break;
                case "--verbose":
                case "-v":
                    opts.Verbose = true;
                    break;
                case "--help":
                case "-h":
                    PrintHelp();
                    Environment.Exit(0);
                    break;
                default:
                    Console.Error.WriteLine($"未知参数: {args[i]}");
                    Console.Error.WriteLine("使用 --help 查看帮助");
                    Environment.Exit(1);
                    break;
            }
        }

        DetectGamePlatform(opts);
        Validate(opts);
        return opts;
    }

    private static void DetectGamePlatform(CliOptions opts)
    {
        if (File.Exists(Path.Combine(opts.GamePath, "GameAssembly.so")) ||
            File.Exists(Path.Combine(opts.GamePath, "UnityPlayer.so")))
        {
            opts.GamePlatform = GamePlatformType.Linux;
        }
        else if (File.Exists(Path.Combine(opts.GamePath, "GameAssembly.dll")) ||
                 File.Exists(Path.Combine(opts.GamePath, "UnityPlayer.dll")))
        {
            opts.GamePlatform = GamePlatformType.Windows;
        }
        else
        {
            var asmFile = Path.GetFileName(opts.GetGameAssemblyPath());
            opts.GamePlatform = asmFile.EndsWith(".so", StringComparison.OrdinalIgnoreCase)
                ? GamePlatformType.Linux
                : GamePlatformType.Windows;
        }
    }

    private static void Validate(CliOptions opts)
    {
        if (string.IsNullOrEmpty(opts.GamePath))
        {
            Console.Error.WriteLine("错误: 必须指定 --game-path（游戏根目录）");
            Environment.Exit(1);
        }

        if (string.IsNullOrEmpty(opts.GameModule))
        {
            Console.Error.WriteLine("错误: 必须指定 --game-module（游戏模块名）");
            Environment.Exit(1);
        }

        if (!Directory.Exists(opts.GamePath))
        {
            Console.Error.WriteLine($"错误: 游戏目录不存在: {opts.GamePath}");
            Environment.Exit(1);
        }

        if (!File.Exists(opts.GetMetadataPath()))
        {
            Console.Error.WriteLine($"错误: global-metadata.dat 不存在: {opts.GetMetadataPath()}");
            Console.Error.WriteLine($"提示: 可使用 --metadata-path 指定自定义路径");
            Environment.Exit(1);
        }
    }

    private static void PrintHelp()
    {
        Console.WriteLine(@"
Il2CppInterop CLI - 为 Unity IL2CPP 游戏生成 Interop Assemblies

用法:
  il2cpp-interop-cli [选项]

必需参数:
  -g, --game-path <path>        游戏根目录
  -m, --game-module <name>      游戏模块名（用于构建 _Data 路径）

可选参数:
  -d, --metadata-path <path>    global-metadata.dat 文件路径
                                （默认: {game-path}/{game-module}_Data/il2cpp_data/Metadata/global-metadata.dat）
  -a, --game-assembly <path>    GameAssembly 文件路径
                                （默认: {game-path}/GameAssembly.dll 或 GameAssembly.so）
  -u, --unity-libs-url <url>    Unity 基础库下载 URL（含 {VERSION} 模板）
                                （默认: https://unity.bepinex.dev/libraries/{VERSION}.zip）
  -l, --unity-libs-dir <path>   本地 unity-libs 目录（设置后跳过下载）
  -o, --output-dir <path>       输出目录（默认: ./interop）
  -n, --no-download             禁止下载 Unity 基础库（使用已有的）
  -x, --scan-method-refs        扫描方法 xref（需要 GameAssembly）
  -r, --deobfuscation-regex     反混淆正则表达式
  --dump-dummy                  保存 Cpp2IL dummy assemblies 到 ./dummy/
  -v, --verbose                 详细日志
  -h, --help                    显示此帮助

示例:
  il2cpp-interop-cli -g ""/mnt/d/SteamLibrary/steamapps/common/Kingdom Two Crowns/"" -m KingdomTwoCrowns
  il2cpp-interop-cli -g ./game -m GameName -o ./output --dump-dummy -v
");
    }
}
