using Org.BouncyCastle.Asn1.Ocsp;
using Serilog;
using SPBody.Helpers;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using ILogger = Serilog.ILogger;

namespace SPBody.Services
{
    public class HistoryLogService
    {
        private static readonly ILogger _logger = Log.ForContext<JsonHelper>();

        private static readonly string sceneName = "historyLogReplay";
        private static readonly string HisRootPath = Path.Combine(AppContext.BaseDirectory, "params", sceneName);
        private static readonly string HisLogPath = Path.Combine(AppContext.BaseDirectory, "params", sceneName, "logPath");
        public static readonly string HisDatPath = Path.Combine(AppContext.BaseDirectory, "params", sceneName, "datPath");
        private static readonly string HisCacheFile = Path.Combine(AppContext.BaseDirectory, "params", sceneName, "cache.txt");
        private static readonly Dictionary<string, string[]> accountDicCache = [];  // 改为存储数组
        private static List<string> accountKeysCache = [];
        private static readonly Dictionary<string, int> headers = [];
        private static int _khbzIdx, _khdmIdx, _jymmIdx, _gddmIdx, _jysdmIdx, _yybdmIdx, _jypjIdx, _yhdmIdx;
        private static readonly Random _random = new();
        private static readonly object _randomLock = new();
        private static readonly ThreadLocal<StringBuilder> _threadSb = new(() => new StringBuilder(16384));  // 预分配16KB
        private static (string placeholder, int index)[] _replacements = [];
        private static CancellationTokenSource _cancellationTokenSource = new();
        private static readonly object _taskLock = new();
        public static readonly List<string> outputFilesList = [];
        private static Task? _currentTask = null;
        private static Action? _onTaskCompleted;

        public static void HisStart(bool useCache, int outputFileCount, CancellationToken cancellationToken = default, Action? onCompleted = null)
        {

            _onTaskCompleted = onCompleted;
            lock (_taskLock)
            {
                _cancellationTokenSource.Cancel();
                _cancellationTokenSource.Dispose();
                _cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                _currentTask = MainRunAsync(useCache, outputFileCount, _cancellationTokenSource.Token);

                // 添加任务完成时的回调
                _currentTask.ContinueWith(t =>
                {
                    _onTaskCompleted?.Invoke();
                }, TaskScheduler.Default);
            }
        }

        // 主方法
        public static async Task MainRunAsync(bool useCache, int outputFileCount, CancellationToken cancellationToken = default)
        {

            var delDatCount = await Tools.DeleteDatFilesAsync(HisDatPath);
            _logger.Information("删除旧的dat文件，文件数量：{msg}", delDatCount);
            await TaskProgress.StartAsync(sceneName);
            _logger.Information("=== MainRunAsync started ===");
            await TaskProgress.UpdateAsync("Initialization", "Initializing environment...");
            try
            {
                if (!useCache)
                {
                    string operationId = Tools.GetOperationId();
                    string getTicketIp = ConfigInfo.GetTicketIp();
                    string getTicketPort = ConfigInfo.GetTicketPort();
                    string sm4Key = ConfigInfo.GetTicketSm4Key();
                    string jypjKey = ConfigInfo.GetTicketJypjKey();
                    int ticketThreads = ConfigInfo.GetTicketThreads();
                    int bodyEncThreads = ConfigInfo.GetTicketEncThreads();
                    bool useDatSimplified = ConfigInfo.GetTicketDatSimplified();
                    string getTicketBodyType = "ciphertext";
                    string casePath = Tools.GetScenePath(sceneName);
                    string cacheFile = Tools.GetCacheFilePath(sceneName);

                    //Step.读取parameter.txt
                    string parameterFilePath = Tools.GetParameterFilePath(sceneName);
                    _logger.Information("[{id}] [账号文件] 读取开始，文件路径：{msg}", operationId, parameterFilePath);
                    var accountLines = FileService.ParseParameterFile(parameterFilePath);
                    _logger.Information("[{id}] [账号文件] 读取结束，文件行数：{msg}", operationId, accountLines.Count);
                    cancellationToken.ThrowIfCancellationRequested();
                    await TaskProgress.UpdateAsync("Preparations[1/7]", $"Number of accounts：{accountLines.Count}");

                    //Step.SM4字段加密
                    _logger.Information("[{id}] [字段加密] 加密开始，预加密行数：{msg}", operationId, accountLines.Count);
                    await SM4Helper.EncryptAsync(operationId, accountLines, sm4Key, cancellationToken);
                    _logger.Information("[{id}] [字段加密] 加密结束，已加密行数：{msg}", operationId, accountLines.Count);
                    cancellationToken.ThrowIfCancellationRequested();
                    await TaskProgress.UpdateAsync("FieldEncryption[2/7]", $"End {accountLines.Count}");

                    //Step.包体加密(Ticket)
                    _logger.Information("[{id}] [包体加密] （取票据）加密开始，预加密行数：{msg}", operationId, accountLines.Count);
                    var getTicketRequestDataList = await TicketRequestProcessor.GenerateAsync(operationId, sceneName, accountLines, sm4Key, getTicketBodyType, cancellationToken);
                    _logger.Information("[{id}] [包体加密] （取票据）加密结束，已加密行数：{msg}", operationId, getTicketRequestDataList.Count);
                    cancellationToken.ThrowIfCancellationRequested();
                    await TaskProgress.UpdateAsync("BodyEncryption[3/7]", $"End {getTicketRequestDataList.Count}");

                    //Step.获取Ticket
                    var processor = new TicketRequestProcessor();
                    _logger.Information("[{id}] [取TICKET] 获取开始，预获取行数：{msg}", operationId, getTicketRequestDataList.Count);
                    var accountLines_plus = await processor.ProcessTicketRequestsAsync(operationId, sceneName, getTicketRequestDataList, ticketThreads, getTicketIp, getTicketPort, cancellationToken);
                    _logger.Information("[{id}] [取TICKET] 获取结束，已获取行数：{msg}", operationId, accountLines_plus.Count);
                    cancellationToken.ThrowIfCancellationRequested();
                    await TaskProgress.UpdateAsync("GetTicket[4/7]", $"End {accountLines_plus.Count}");

                    //Step.生成票据
                    _logger.Information("[{id}] [生成JYPJ] （取票据）加密开始，预加密行数：{msg}", operationId, accountLines_plus.Count);
                    JypjHelper.Encrypt(accountLines_plus, jypjKey, cancellationToken);
                    _logger.Information("[{id}] [生成JYPJ] （取票据）加密结束，已加密行数：{msg}", operationId, accountLines_plus.Count);
                    cancellationToken.ThrowIfCancellationRequested();
                    await TaskProgress.UpdateAsync("GenerateJypj[5/7]", $"End {accountLines_plus.Count}");

                    //Step.写入缓存文件
                    _logger.Information(sceneName, "[{id}] [写入缓存] （多接口）写入开始：{cacheFile}", operationId, cacheFile);
                    FileService.WriteCacheFile(accountLines_plus, cacheFile);
                    _logger.Information("[{id}] [写入缓存] （多接口）写入结束：{cacheFile}", operationId, cacheFile);
                    cancellationToken.ThrowIfCancellationRequested();
                    await TaskProgress.UpdateAsync("WriteCache[7/7]", $"End");
                }

                await TaskProgress.UpdateAsync("Initialization", "Environment check completed, loading cache...");
                await LoadCacheAsync(cancellationToken);
                await TaskProgress.UpdateAsync("Initialization", "Cache loaded successfully, processing log files...");

                Stopwatch stopwatch = new();
                stopwatch.Start();
                string[] logFiles = Directory.GetFiles(HisLogPath);
                Array.Sort(logFiles);
                await TaskProgress.UpdateAsync("Processing", $"Found {logFiles.Length} log files, processing...");

                _logger.Information($"Encrypted file path: {HisLogPath}");

                var writers = await InitializeAsync(outputFileCount, cancellationToken);
                var lineCounts = new long[outputFileCount]; // 记录每个文件的行数
                await TaskProgress.UpdateAsync("Processing", $"Output files initialized, encrypting log files...");

                try
                {
                    long totalRow = 0;
                    int currentFileIndex = 0;

                    await foreach (var bodyEnc in ReadLogFilesAsync(logFiles, cancellationToken))
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        writers[currentFileIndex].WriteLine(bodyEnc);
                        lineCounts[currentFileIndex]++; // 累加行数
                        currentFileIndex = (currentFileIndex + 1) % outputFileCount;
                        totalRow++;

                        if (totalRow % 100000 == 0)
                        {
                            await TaskProgress.UpdateAsync("Processing", $"Processed {totalRow:N0} rows...");
                            _logger.Information($"Processed {totalRow:N0} rows");
                        }
                    }

                    // 刷新所有缓冲区
                    foreach (var writer in writers)
                    {
                        await writer.FlushAsync();
                    }

                    stopwatch.Stop();
                    await TaskProgress.UpdateAsync("Processing", $"Processing completed! Total rows: {totalRow:N0}, elapsed: {stopwatch.Elapsed.TotalSeconds:F3} seconds");
                    _logger.Information($"Processing completed! Total rows: {totalRow:N0}, elapsed: {stopwatch.Elapsed.TotalSeconds:F3}s");

                    foreach (var outputPath in outputFilesList)
                    {
                        if (File.Exists(outputPath))
                        {
                            var fileInfo = new FileInfo(outputPath);
                            await TaskProgress.UpdateAsync("Completed", $"File {Path.GetFileName(outputPath)} size: {fileInfo.Length / 1024.0 / 1024.0:F2} MB");
                            _logger.Information($"File {Path.GetFileName(outputPath)} size: {fileInfo.Length / 1024.0 / 1024.0:F2} MB");
                        }
                        else
                        {
                            await TaskProgress.UpdateAsync("Completed", $"File does not exist: {outputPath}");
                            _logger.Warning($"File does not exist: {outputPath}");
                        }
                    }


                    // 输出文件统计信息（使用记录的行数）
                    //for (int i = 0; i < outputFileCount; i++)
                    //{
                    //    string outputPath = Path.Combine(HisDatPath, $"output_{i + 1}.txt");
                    //    if (File.Exists(outputPath))
                    //    {
                    //        var fileInfo = new FileInfo(outputPath);
                    //        await TaskProgress.UpdateAsync("Completed", $"File output_{i + 1}.txt size: {fileInfo.Length / 1024.0 / 1024.0:F2} MB, rows: {lineCounts[i]:N0}");
                    //        _logger.Information($"File output_{i + 1}.txt size: {fileInfo.Length / 1024.0 / 1024.0:F2} MB, rows: {lineCounts[i]:N0}");
                    //    }
                    //}

                    await TaskProgress.CompleteAsync($"History log encryption task completed! Total rows: {totalRow:N0}, elapsed: {stopwatch.Elapsed.TotalSeconds:F3} seconds");
                    _logger.Information("=== Execution completed ===");
                }
                finally
                {
                    foreach (var writer in writers)
                    {
                        writer?.Dispose();
                    }
                }

            }
            catch (OperationCanceledException)
            {
                await TaskProgress.CancelAsync("History log encryption task has been cancelled by user");
                _logger.Warning("History log encryption task has been cancelled by user");
            }
            catch (Exception ex)
            {
                await TaskProgress.FailAsync("MainRunAsync", $"History log encryption task failed: {ex.Message}");
                _logger.Error(ex, "History log encryption task failed");
                throw; // 重新抛出，让调用方知道发生了错误
            }
        }

        // 检查文件和目录
        public static async Task CheckEnvAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // 检查并创建必要的目录
            if (!Directory.Exists(HisRootPath))
            {
                Directory.CreateDirectory(HisRootPath);
            }
            cancellationToken.ThrowIfCancellationRequested();

            if (!Directory.Exists(HisDatPath))
            {
                Directory.CreateDirectory(HisDatPath);
            }

            cancellationToken.ThrowIfCancellationRequested();

            // 检查日志文件目录是否存在且有文件
            if (!Directory.Exists(HisLogPath))
            {
                Directory.CreateDirectory(HisLogPath);
                await TaskProgress.FailAsync("CheckEnv", $"Source encrypted file directory has no files: {HisLogPath}");
                _logger.Error($"Source encrypted file directory has no files: {HisLogPath}");
                throw new Exception($"Source encrypted file directory has no files: {HisLogPath}");
            }
            else
            {
                int fileCount = Directory.GetFiles(HisLogPath).Length;
                if (fileCount == 0)
                {
                    await TaskProgress.FailAsync("CheckEnv", $"Source encrypted file directory has no files: {HisLogPath}");
                    _logger.Error($"Source encrypted file directory has no files: {HisLogPath}");
                    throw new Exception($"Source encrypted file directory has no files: {HisLogPath}");
                }
            }

            if (File.Exists(HisCacheFile))
            {
                using var reader = new StreamReader(HisCacheFile);
                long lineCount = 0;
                //while (await reader.ReadLineAsync(cancellationToken) != null) lineCount++;
                string? line;
                while ((line = await reader.ReadLineAsync(cancellationToken)) != null)
                {
                    lineCount++;
                    // 每读取1000行检查一次取消状态
                    if (lineCount % 1000 == 0)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                    }
                }

                if (lineCount == 0)
                {
                    _logger.Error($"Cache file has no content: {HisCacheFile}");
                    await TaskProgress.FailAsync("CheckEnv", $"Cache file has no content: {HisCacheFile}");
                    throw new Exception($"Cache file has no content: {HisCacheFile}");
                }
                await TaskProgress.UpdateAsync("CheckEnv", $"Cache file check passed, rows: {lineCount}");
                _logger.Information($"Cache file rows: {lineCount}, path: {HisCacheFile}");
            }
            else
            {
                var cacheFileName = Path.GetFileName(HisCacheFile);
                await TaskProgress.FailAsync("CheckEnv", $"Cache file does not exist: {cacheFileName}");
                _logger.Error($"Cache file does not exist: {cacheFileName}");
                throw new Exception($"Cache file does not exist: {cacheFileName}");
            }


        }

        // 加载缓存
        private static async Task LoadCacheAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            accountDicCache.Clear();
            string[] keywords = ["khbz", "jymm", "khdm", "gddm", "yybdm", "jysdm", "yhdm", "khbz_c", "jymm_c", "khdm_c", "jypj"];

            try
            {
                // 异步读取所有行
                string[] lines = await File.ReadAllLinesAsync(HisCacheFile, cancellationToken);
                await TaskProgress.UpdateAsync("LoadCache", $"Loading cache file, total {lines.Length} rows...");
                cancellationToken.ThrowIfCancellationRequested();

                for (int idx = 0; idx < lines.Length; idx++)
                {
                    string line = lines[idx];

                    // 每处理100行检查一次取消状态
                    if (idx % 100 == 0)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                    }

                    //跳过空行
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    var lineArr = line.Split(",");

                    if (lineArr.Length <= 8)
                    {
                        _logger.Warning($"Cache file line format incorrect, column count less than 8: {line}");
                        continue;
                    }
                    string key = lineArr[7].Trim();
                    // 检查 key 是否为空
                    if (string.IsNullOrEmpty(key))
                    {
                        _logger.Warning($"Key is empty, skipped: {line}");
                        continue;
                    }
                    //取行头
                    if (idx == 0)  // 第一行
                    {
                        var missingKeywords = keywords.Where(k => !line.Contains(k)).ToList();
                        if (missingKeywords.Count != 0)
                        {
                            await TaskProgress.FailAsync("LoadCache", $"Cache file first line missing following fields, may cause subsequent replacement failures: {string.Join(", ", missingKeywords)}");
                            _logger.Error($"Cache file first line missing following fields, may cause subsequent replacement failures: {string.Join(", ", missingKeywords)}");
                            throw new Exception($"Cache file first line missing following fields, may cause subsequent replacement failures: {string.Join(", ", missingKeywords)}");
                        }
                        else
                        {
                            string[] headerArr = lineArr;
                            headers.Clear();
                            for (int i = 0; i < headerArr.Length; i++)
                            {
                                headers[headerArr[i]] = i;
                            }

                            _khbzIdx = headers["khbz_c"];
                            _khdmIdx = headers["khdm_c"];
                            _jymmIdx = headers["jymm_c"];
                            _gddmIdx = headers["gddm"];
                            _jysdmIdx = headers["jysdm"];
                            _yybdmIdx = headers["yybdm"];
                            _jypjIdx = headers["jypj"];
                            _yhdmIdx = headers["yhdm"];
                        }
                    }
                    else
                    {
                        accountDicCache[key] = lineArr;
                    }
                }

                cancellationToken.ThrowIfCancellationRequested();

                // 将键列表缓存到内存中，避免每次随机访问时都从字典中获取键集合
                accountKeysCache = [.. accountDicCache.Keys];
                if (accountDicCache.Count == 0)
                {
                    await TaskProgress.FailAsync("LoadCache", $"Cache loading failed: no valid cache data");
                    _logger.Error($"Cache loading failed: no valid cache data");
                    throw new Exception("Cache loading failed: no valid cache data");
                }

                _replacements =
                [
                    ("{khbz}", _khbzIdx),
                    ("{khdm}", _khdmIdx),
                    ("{gddm}", _gddmIdx),
                    ("{yybdm}", _yybdmIdx),
                    ("{jysdm}", _jysdmIdx),
                    ("{jypj}", _jypjIdx),
                    ("{jymm}", _jymmIdx),
                    ("{zjmm}", _jymmIdx),
                    ("{yhmm}", _jymmIdx),
                    ("{yhdm}", _yhdmIdx)
                ];

                await TaskProgress.UpdateAsync("LoadCache", $"Cache loading completed, total {accountDicCache.Count} records");
                _logger.Information($"Cache loading completed, total {accountKeysCache.Count} records");
            }
            catch (FileNotFoundException ex)
            {
                await TaskProgress.FailAsync("LoadCache", $"Cache file not found: {HisCacheFile}");
                _logger.Error(ex, $"Cache file not found: {HisCacheFile}");
                throw;
            }
            catch (IOException ex)
            {
                await TaskProgress.FailAsync("LoadCache", $"IO error occurred while reading cache file: {HisCacheFile}");
                _logger.Error(ex, $"Failed to read cache file: {HisCacheFile}");
                throw;
            }
            catch (OperationCanceledException)
            {
                await TaskProgress.CancelAsync("Cache loading operation cancelled");
                _logger.Warning("Cache loading operation cancelled");
                throw;
            }
            catch (Exception ex)
            {
                await TaskProgress.FailAsync("LoadCache", $"Unexpected error occurred while loading cache: {ex.Message}");
                _logger.Error(ex, "Unexpected error occurred while loading cache");
                throw;
            }
        }

        // 初始化
        private static async Task<StreamWriter[]> InitializeAsync(int outputFileCount, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();


            // 优化文件删除：使用异步方法，并增加日志输出
            var delCount = await Tools.DeleteAllFilesAsync(HisDatPath);
            int fileCount = Directory.GetFiles(HisDatPath).Length;
            if (fileCount == 0)
            {
                await TaskProgress.UpdateAsync("Initialization", $"Directory {HisDatPath} exists and has no files. Deleted {delCount} files.");
                _logger.Information($"Directory {HisDatPath} exists and has no files. Deleted {delCount} files.");
            }
            else
            {
                await TaskProgress.FailAsync("Initialization", $"Directory {HisDatPath} exists and {fileCount} files cannot be deleted. Deleted {delCount} files. Please check directory permissions or manually clean up and retry.");
                _logger.Warning($"Directory {HisDatPath} exists and {fileCount} files cannot be deleted. Deleted {delCount} files.");
                throw new Exception($"Directory {HisDatPath} exists and {fileCount} files cannot be deleted. Deleted {delCount} files. Please check directory permissions or manually clean up and retry.");
            }
            cancellationToken.ThrowIfCancellationRequested();
            // 创建 StreamWriter 数组，预分配缓冲区
            var writers = new StreamWriter[outputFileCount];
            outputFilesList.Clear();
            for (int i = 0; i < outputFileCount; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string outputPath = Path.Combine(HisDatPath, $"output_{i + 1}.dat");
                outputFilesList.Add(outputPath);
                var fs = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None, 131072);
                writers[i] = new StreamWriter(fs, Encoding.UTF8, 131072);
            }
            return writers;
        }
        // 日志文件处理
        public static async IAsyncEnumerable<string> ReadLogFilesAsync(string[] logFiles, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        //private static async IAsyncEnumerable<string> ReadLogFilesAsync(string[] logFiles, CancellationToken cancellationToken = default)
        {
            string sm4Key = ConfigInfo.GetTicketSm4Key();
            var Sm4ctx = SM4UTIL.Set_Encrypt_ECB_ctx(sm4Key);

            foreach (var orgFile in logFiles)
            {
                // 检查取消状态
                cancellationToken.ThrowIfCancellationRequested();
                await TaskProgress.UpdateAsync("Processing", $"Processing file: {Path.GetFileName(orgFile)}");
                _logger.Information($"Start processing encrypted file: {Path.GetFileName(orgFile)}");

                // 使用更大的缓冲区提高读取性能
                using var fileStream = new FileStream(orgFile, FileMode.Open, FileAccess.Read, FileShare.Read, 262144, FileOptions.Asynchronous);
                using var reader = new StreamReader(fileStream, Encoding.UTF8);

                string? line;
                int lineCount = 0;
                while ((line = await reader.ReadLineAsync(cancellationToken)) != null)
                {
                    // 每处理1000行检查一次取消状态
                    lineCount++;
                    if (lineCount % 1000 == 0)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                    }

                    //包体加密
                    string? bodyEnc = EncryptBodyAsync(line, Sm4ctx);
                    if (bodyEnc != null)
                    {
                        yield return bodyEnc;
                    }
                }
                await TaskProgress.UpdateAsync("Processing", $"File {Path.GetFileName(orgFile)} processing completed, processed {lineCount} rows");
                _logger.Information($"File {Path.GetFileName(orgFile)} processing completed, processed {lineCount} rows");
            }
        }
        // 包体加密
        private static string? EncryptBodyAsync(string line, SM4_Context Sm4ctx)
        {
            string[] lineArr = line.Split('&');
            if (lineArr.Length < 3) return null;
            string url = lineArr[0];
            string khbz_c = lineArr[1];
            string baseBody = lineArr[2];

            //匹配参数化账号替换
            if (accountDicCache.TryGetValue(khbz_c, out string[]? value))
            {
                baseBody = ReplaceVars(value, baseBody);
            }
            else//随机参数化账号替换
            {

                string[] randomAccount;
                lock (_randomLock)
                {
                    string randomKey = accountKeysCache[_random.Next(accountKeysCache.Count)];
                    randomAccount = accountDicCache[randomKey];
                    baseBody = ReplaceVars(randomAccount, baseBody);
                }
            }

            //包体加密
            string encBody = "{\"cTxt\":\"" + SM4UTIL.Encrypt_ECB2(baseBody, Sm4ctx) + "\"}";
            string msgid = System.Guid.NewGuid().ToString("D").ToUpper();//随机生成msgid
            string appsign = SM4UTIL.GenerateAppSign(url, msgid, encBody);
            return $"{url},{encBody},{msgid},{appsign}";
        }

        // 包体参数化替换
        private static string ReplaceVars(string[] accountArr, string baseBody)
        {
            var sb = _threadSb.Value!;
            sb.Clear();
            sb.Append(baseBody);
            foreach (var (placeholder, index) in _replacements)
            {
                sb.Replace(placeholder, accountArr[index]);
            }
            return sb.ToString();
        }

        //private static async Task GenOutputFileList(int outputFileCount)
        //{
        //    var fileList = new List<string>();
        //    for (int i = 0; i < outputFileCount; i++)
        //    {
        //        fileList.Add(Path.Combine(HisDatPath, $"output_{i + 1}.dat"));
        //    }
        //    outputFilesList = fileList;
        //}



        public static async Task<string> StopAsync()
        {

            // if (_logsTaskStatus != LogsTaskStatus.Running)
            // {
            //     await TaskProgress.UpdateAsync("Stop", "没有正在运行的任务可供停止");
            //     _logger.Warning("没有正在运行的任务");
            // }

            _cancellationTokenSource.Cancel();
            if (_currentTask != null && _currentTask.Status == TaskStatus.Running)
            {
                _logger.Warning("Task cancellation failed");
                return "Task cancellation failed";
            }
            else if (_currentTask != null && _currentTask.Status == TaskStatus.Canceled)
            {
                _logger.Warning("Task cancelled");
                return "Task cancelled";

            }
            else
            {
                _logger.Warning("Other error");
                return "Other error";

            }
            //_ = _bodyTask.Status;
            //_logsTaskStatus = LogsTaskStatus.Canceled;
            //await TaskProgress.CancelAsync("用户已请求停止历史日志加密任务");
            //return _logsTaskStatus;
        }


    }


    public enum LogsTaskStatus
    {
        Idle,       // 空闲
        Running,    // 运行中
        Completed,  // 已完成
        Canceled    // 已取消
    }
}