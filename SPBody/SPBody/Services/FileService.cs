using Serilog;
using SPBody.Helpers;
using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;
using static SPBody.Helpers.EntityClass;
using ILogger = Serilog.ILogger;

namespace SPBody.Services
{
    public class FileService
    {
        private static readonly ILogger _logger = Log.ForContext<FileService>();
        private const string Separator = "&&";

        //读缓存文件
        public static List<ResponseResult> ReadCacheFile(string filePath)
        {
            var accounts = new List<ResponseResult>();

            using (var reader = new StreamReader(filePath, Encoding.UTF8))
            {
                // 跳过表头
                string? headerLine = reader.ReadLine();  // 使用可为null的类型
                if (headerLine == null) return accounts;

                // 读取数据行
                string? line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;

                    var fields = line.Split(',');
                    if (fields.Length < 11) continue; // 确保有足够字段

                    var account = new ResponseResult
                    {
                        Khbz = fields[0],
                        Jymm = fields[1],
                        Khdm = fields[2],
                        Gddm = fields[3],
                        Yybdm = fields[4],
                        Jysdm = fields[5],
                        Yhdm = fields[6],
                        Khbz_c = fields[7],
                        Jymm_c = fields[8],
                        Khdm_c = fields[9],
                        Jypj = fields[10]
                    };

                    accounts.Add(account);
                }
            }

            return accounts;
        }
        public static void WriteCacheFile(List<ResponseResult> accounts, string filePath)
        {
            // 使用大缓冲区减少IO操作次数
            const int bufferSize = 65536; // 64KB缓冲区，SSD的最佳大小

            using (var writer = new StreamWriter(filePath, false, Encoding.UTF8, bufferSize))
            {
                // 写入表头
                writer.WriteLine("khbz,jymm,khdm,gddm,yybdm,jysdm,yhdm,khbz_c,jymm_c,khdm_c,jypj");

                // 预定义常用字符串以减少分配
                const char comma = ',';
                // 遍历所有账户
                for (int i = 0; i < accounts.Count; i++)
                {
                    var account = accounts[i];

                    // 逐个字段写入，避免字符串连接开销
                    // 这是性能最高的方式：直接写入StreamWriter的缓冲区
                    WriteField(writer, account.Khbz ?? string.Empty, comma);
                    WriteField(writer, account.Jymm ?? string.Empty, comma);
                    WriteField(writer, account.Khdm ?? string.Empty, comma);
                    WriteField(writer, account.Gddm ?? string.Empty, comma);
                    WriteField(writer, account.Yybdm ?? string.Empty, comma);
                    WriteField(writer, account.Jysdm ?? string.Empty, comma);
                    WriteField(writer, account.Yhdm ?? string.Empty, comma);
                    WriteField(writer, account.Khbz_c ?? string.Empty, comma);
                    WriteField(writer, account.Jymm_c ?? string.Empty, comma);
                    WriteField(writer, account.Khdm_c ?? string.Empty, comma);
                    WriteField(writer, account.Jypj ?? string.Empty, comma, isLast: true);
                }
            }
        }
        //写DAT文件
        public static async Task WriteDatFileOptimized(string operationId, string caseName, string apiPath, IAsyncEnumerable<ApiRequestData> dataStream)
        {
            var step = "写DAT文件";
            var logInfoTag = $"[{operationId}] [{step}] [{apiPath}]";
            string datFilename = Tools.UrlToFilename(apiPath);
            string casePath = Tools.GetScenePath(caseName);
            string outputPath = Path.Combine(casePath, datFilename);

            _logger.Information($"{logInfoTag} 开始流式写入：{outputPath}");

            // 使用较小的缓冲区，边读边写
            using var fileStream = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None,
                   8192, FileOptions.SequentialScan);
            using var writer = new StreamWriter(fileStream, Encoding.UTF8, 8192);
            // 写入表头
            await writer.WriteLineAsync("khbz&&yybdm&&jypj&&body0&&body1&&msgid&&appsign");

            int count = 0;
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            // 流式处理，每条记录立即写入
            await foreach (var item in dataStream)
            {
                await writer.WriteAsync(item.Khbz ?? "");
                await writer.WriteAsync(Separator);
                await writer.WriteAsync(item.Yybdm ?? "");
                await writer.WriteAsync(Separator);
                await writer.WriteAsync(item.Jypj ?? "");
                await writer.WriteAsync(Separator);
                await writer.WriteAsync(item.Body0 ?? "");
                await writer.WriteAsync(Separator);
                await writer.WriteAsync(item.Body1 ?? "");
                await writer.WriteAsync(Separator);
                await writer.WriteAsync(item.Msgid ?? "");
                await writer.WriteAsync(Separator);
                await writer.WriteAsync(item.Appsign ?? "");
                await writer.WriteLineAsync();

                count++;

                // 每1万条输出一次进度
                //if (count % 10000 == 0)
                //{
                //    _logger.Information($"{logInfoTag} 已写入 {count:N0} 条记录");
                //}
            }

            await writer.FlushAsync();
            stopwatch.Stop();

            FileInfo fileInfo = new(outputPath);
            _logger.Information($"{logInfoTag} 写入完成 | 行数：{count:N0} | 大小：{FormatFileSize(fileInfo.Length)} | 耗时：{stopwatch.Elapsed.TotalSeconds:F2}秒");
        }
        public static async Task WriteDatFile(string operationId, string caseName, string apiPath, List<ApiRequestData> dataList)
        {
            var step = "写DAT文件";
            var logInfoTag = $"[{operationId}] [{step}] [{apiPath}]";
            string datFilename = Tools.UrlToFilename(apiPath);
            string casePath = Tools.GetScenePath(caseName);
            string outputPath = Path.Combine(casePath, datFilename);

            _logger.Information($"{logInfoTag} 写入文件开始：{outputPath}");

            if (dataList == null || dataList.Count == 0)
            {
                var aneMsg = "待写入数据为空，跳过文件生成";
                _logger.Warning($"{logInfoTag} {aneMsg}");
                await TaskProgress.FailAsync(step, aneMsg);
                throw new ArgumentNullException(aneMsg);
            }

            int totalCount = dataList.Count;
            DateTime startTime = DateTime.Now;

            // ========== 新增：整体计时开始 ==========
            var totalStopwatch = System.Diagnostics.Stopwatch.StartNew();

            // ========== 修复：合理的配置参数 ==========
            int cpuCoreCount = Environment.ProcessorCount;
            // 批次大小：按「记录数」划分（更可控），而非字节数
            int batchRecordCount = totalCount < 100000 ? 1000 : 5000; // 小数据量1000条/批，大数据量5000条/批
                                                                      // 队列容量：按批次数量配置，预留足够缓冲
            int queueCapacity = totalCount < 100000 ? cpuCoreCount * 5 : cpuCoreCount * 10;

            // 文件缓冲区：保持原有逻辑，但建议最小8MB
            int fileBufferSize = Math.Max(4 * 1024 * 1024, totalCount < 100000 ? 4 * 1024 * 1024 : 16 * 1024 * 1024);

            var block = new BlockingCollection<string>(queueCapacity);

            // ========== 新增：生产者计时 ==========
            var producerStopwatch = new System.Diagnostics.Stopwatch();
            var consumerStopwatch = new System.Diagnostics.Stopwatch();

            // ========== 修复：消费者（多线程写入优化 + 批量刷盘） ==========
            Task writerTask = Task.Run(() =>
            {
                try
                {
                    // 消费者开始计时
                    consumerStopwatch.Start();

                    // 配置FileStream：异步写入 + 大缓冲区 + 顺序写入优化
                    using (var fileStream = new FileStream(outputPath,
                               FileMode.Create, FileAccess.Write, FileShare.None,
                               fileBufferSize, FileOptions.SequentialScan))
                    using (var writer = new StreamWriter(fileStream, Encoding.UTF8, fileBufferSize))
                    {
                        // 写入表头
                        writer.WriteLine("khbz&&yybdm&&jypj&&body0&&body1&&msgid&&appsign");
                        writer.Flush(); // 表头立即刷盘

                        int processedCount = 0;
                        // 批量读取队列中的数据，减少IO次数
                        foreach (var batch in block.GetConsumingEnumerable())
                        {
                            writer.Write(batch);
                            processedCount += batch.Split(Environment.NewLine).Length - 1; // 估算处理条数

                            // 每处理10批次刷一次盘，平衡性能和数据安全性
                            if (processedCount % (batchRecordCount * 50) == 0)
                            {
                                writer.Flush();
                            }
                        }

                        writer.Flush(); // 最后刷盘，确保所有数据写入
                    }

                    // 消费者结束计时
                    consumerStopwatch.Stop();

                    // 完成日志
                    TimeSpan elapsed = DateTime.Now - startTime;
                    FileInfo fileInfo = new FileInfo(outputPath);
                    _logger.Information(
                        $"{logInfoTag} 写入文件结束 | " +
                        $"行数：{totalCount:N0} | 大小：{FormatFileSize(fileInfo.Length)} | " +
                        $"耗时：{elapsed.TotalSeconds:F2}秒 | 速度：{(totalCount / elapsed.TotalSeconds):N0}行/秒");
                }
                catch (Exception ex)
                {
                    consumerStopwatch.Stop();
                    var aneMsg = $"Dat文件写入失败：{ex.Message}";
                    _logger.Error($"{logInfoTag} {aneMsg}");
                    _ = TaskProgress.FailAsync(step, aneMsg);
                    throw new Exception(aneMsg);
                }
            });

            // ========== 修复：生产者（按记录数批次 + 合理并行度） ==========
            try
            {
                // 生产者开始计时
                producerStopwatch.Start();

                Parallel.ForEach(
                    Partitioner.Create(0, dataList.Count),
                    new ParallelOptions
                    {
                        // 并行度：CPU核心数×0.75，避免CPU竞争
                        MaxDegreeOfParallelism = (int)Math.Ceiling(cpuCoreCount * 0.75)
                    },
                    range =>
                    {
                        // 初始化StringBuilder：指定容量，避免频繁扩容
                        var sb = new StringBuilder(batchRecordCount * 100); // 预估每条记录约100字符
                        int recordCountInBatch = 0;

                        for (int i = range.Item1; i < range.Item2; i++)
                        {
                            var item = dataList[i];
                            // 拼接一行数据（空值处理保持原有逻辑）
                            sb.Append(item.Khbz ?? "")
                              .Append(Separator)
                              .Append(item.Yybdm ?? "")
                              .Append(Separator)
                              .Append(item.Jypj ?? "")
                              .Append(Separator)
                              .Append(item.Body0 ?? "")
                              .Append(Separator)
                              .Append(item.Body1 ?? "")
                              .Append(Separator)
                              .Append(item.Msgid ?? "")
                              .Append(Separator)
                              .Append(item.Appsign ?? "")
                              .AppendLine();

                            recordCountInBatch++;

                            // 修复：按「记录数」判断批次，而非字符数/字节数
                            if (recordCountInBatch >= batchRecordCount)
                            {
                                block.Add(sb.ToString());
                                sb.Clear();
                                recordCountInBatch = 0;
                            }
                        }

                        // 提交剩余数据
                        if (sb.Length > 0)
                        {
                            block.Add(sb.ToString());
                        }
                    });

                // 生产者结束计时
                producerStopwatch.Stop();
            }
            catch (Exception ex)
            {
                producerStopwatch.Stop();
                var aneMsg = $"生产者处理数据失败：{ex.Message}";
                block.CompleteAdding(); // 确保消费者退出
                _logger.Error($"{logInfoTag} {aneMsg}");
                await TaskProgress.FailAsync(step, aneMsg);
                throw new Exception(aneMsg);
            }

            // 标记队列完成，等待消费者写入完毕
            block.CompleteAdding();
            writerTask.Wait();

            // ========== 新增：性能统计日志 ==========
            totalStopwatch.Stop();
            _logger.Information(
                $"{logInfoTag} 性能统计 | " +
                $"生产者耗时：{producerStopwatch.ElapsedMilliseconds}ms | " +
                $"消费者耗时：{consumerStopwatch.ElapsedMilliseconds}ms | " +
                $"总耗时：{totalStopwatch.ElapsedMilliseconds}ms | " +
                $"队列容量：{queueCapacity} | 批次大小：{batchRecordCount}");
        }
        public static async Task WriteDatFile(string operationId, string caseName, string apiPath,List<ApiRequestData> dataList,CancellationToken cancellationToken)
        {

            var step = "写DAT文件";
            var logInfoTag = $"[{operationId}] [{step}] [{apiPath}]";
            _logger.Information($"{logInfoTag} 写入文件开始");

            string datFilename = Tools.UrlToFilename(apiPath);
            string casePath = Tools.GetScenePath(caseName);
            string outDatFilePath = Path.Combine(casePath, datFilename);

            if (dataList == null || dataList.Count == 0)
            {
                var aneMsg = "待写入数据为空，跳过文件生成";
                _logger.Warning($"{logInfoTag} {aneMsg}");
                await TaskProgress.FailAsync(step, aneMsg);
                throw new ArgumentNullException(aneMsg);
            }

            int totalCount = dataList.Count;
            DateTime startTime = DateTime.Now;
            await Task.Delay(10 * 1000, cancellationToken);
            // 配置参数
            int cpuCoreCount = Environment.ProcessorCount;
            int batchRecordCount = totalCount < 100000 ? 1000 : 5000;
            int queueCapacity = totalCount < 100000 ? cpuCoreCount * 5 : cpuCoreCount * 10;
            int fileBufferSize = Math.Max(4 * 1024 * 1024, totalCount < 100000 ? 4 * 1024 * 1024 : 16 * 1024 * 1024);

            using var block = new BlockingCollection<string>(queueCapacity);

            // 创建链接的 CancellationTokenSource
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var token = linkedCts.Token;

            // 注册取消时的清理
            token.Register(() =>
            {
                _logger.Warning($"{logInfoTag} 接收到取消信号，正在终止写入...");
                block.CompleteAdding();
            });

            // ========== 消费者 ==========
            Task writerTask = Task.Run(() =>
            {
                try
                {
                    using (var fileStream = new FileStream(outDatFilePath,
                               FileMode.Create, FileAccess.Write, FileShare.None,
                               fileBufferSize, FileOptions.SequentialScan))
                    using (var writer = new StreamWriter(fileStream, Encoding.UTF8, fileBufferSize))
                    {
                        // 写入表头
                        writer.WriteLine("khbz&&yybdm&&jypj&&body0&&body1&&msgid&&appsign");
                        writer.Flush();

                        int processedCount = 0;

                        // 遍历队列，支持取消
                        foreach (var batch in block.GetConsumingEnumerable())
                        {
                            // 每次处理前检查取消
                            token.ThrowIfCancellationRequested();

                            writer.Write(batch);
                            processedCount++; // 这里是批次计数，不是行数

                            // 每处理10批次刷一次盘
                            if (processedCount % 10 == 0)
                            {
                                writer.Flush();
                            }
                        }

                        writer.Flush();

                        // 正常完成日志（未取消才记录）
                        if (!token.IsCancellationRequested)
                        {
                            TimeSpan elapsed = DateTime.Now - startTime;
                            FileInfo fileInfo = new FileInfo(outDatFilePath);
                            _logger.Information(
                                $"{logInfoTag} 写入文件结束 | " +
                                $"行数：{totalCount:N0} | 大小：{FormatFileSize(fileInfo.Length)} | " +
                                $"耗时：{elapsed.TotalSeconds:F2}秒 | 速度：{(totalCount / elapsed.TotalSeconds):N0}行/秒");
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    _logger.Warning($"{logInfoTag} 写入操作被用户取消");

                    // 删除未完成文件
                    try
                    {
                        if (File.Exists(outDatFilePath))
                        {
                            File.Delete(outDatFilePath);
                            _logger.Information($"{logInfoTag} 已删除未完成的文件：{outDatFilePath}");
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.Error($"{logInfoTag} 删除未完成文件失败：{ex.Message}");
                    }

                    throw;
                }
                catch (Exception ex)
                {
                    _logger.Error($"{logInfoTag} 写入失败：{ex.Message}");
                    throw;
                }
            }, token);

            // ========== 生产者 ==========
            try
            {
                // 使用普通的 for 循环替代 Parallel.ForEach，更容易控制取消
                int totalBatches = 0;
                var sb = new StringBuilder();
                int recordCountInBatch = 0;

                for (int i = 0; i < dataList.Count; i++)
                {
                    // 定期检查取消
                    token.ThrowIfCancellationRequested();

                    var item = dataList[i];
                    sb.Append(item.Khbz ?? "")
                      .Append("&&")
                      .Append(item.Yybdm ?? "")
                      .Append("&&")
                      .Append(item.Jypj ?? "")
                      .Append("&&")
                      .Append(item.Body0 ?? "")
                      .Append("&&")
                      .Append(item.Body1 ?? "")
                      .Append("&&")
                      .Append(item.Msgid ?? "")
                      .Append("&&")
                      .Append(item.Appsign ?? "")
                      .AppendLine();

                    recordCountInBatch++;

                    if (recordCountInBatch >= batchRecordCount || i == dataList.Count - 1)
                    {
                        // 添加到队列（支持取消）
                        block.Add(sb.ToString(), token);

                        sb.Clear();
                        recordCountInBatch = 0;
                        totalBatches++;

                        // 每100批次更新一次进度
                        //if (totalBatches % 100 == 0)
                        //{
                        //    int processedRows = Math.Min(i + 1, dataList.Count);
                        //    _logger.Debug($"{logInfoTag} 进度：{processedRows}/{dataList.Count} 行");
                        //}
                    }
                }
            }
            catch (OperationCanceledException)
            {
                _logger.Warning($"{logInfoTag} 生产者收到取消信号");
                block.CompleteAdding();
                throw;
            }
            catch (Exception ex)
            {
                _logger.Error($"{logInfoTag} 生产者处理数据失败：{ex.Message}");
                block.CompleteAdding();
                throw;
            }

            // 标记队列完成
            block.CompleteAdding();

            // 等待消费者完成，支持取消
            try
            {
                // 使用 WhenAny 实现可取消的等待
                var completedTask = await Task.WhenAny(writerTask, Task.Delay(-1, token));
                if (completedTask != writerTask)
                {
                    throw new OperationCanceledException(token);
                }
                await writerTask; // 传播可能的异常
            }
            catch (OperationCanceledException)
            {
                _logger.Warning($"{logInfoTag} 等待写入完成时被取消");
                throw;
            }
        }
        //解析参数文件（CSV格式）
        public static List<ParameterFileConfig> ParseParameterFile(string filePath)
        {
            var lines = File.ReadAllLines(filePath);
            var headers = lines[0].Split(',', StringSplitOptions.TrimEntries);
            var result = new List<ParameterFileConfig>(lines.Length - 1);
            var lockObj = new object();

            // 数据行
            if (headers == null)
            {
                throw new InvalidOperationException("未找到表头");
            }

            Parallel.For(1, lines.Length, i =>
            {
                if (string.IsNullOrEmpty(lines[i]))
                    return;

                var values = lines[i].Split(',', StringSplitOptions.TrimEntries);
                if (values.Length != headers.Length)
                    return;

                var account = new ParameterFileConfig
                {
                    Khbz = values[0],
                    Jymm = values[1],
                    Khdm = values[2],
                    Gddm = values[3],
                    Yybdm = values[4],
                    Jysdm = values[5],
                    Yhdm = values[6]
                };

                lock (lockObj)
                {
                    result.Add(account);
                }
            });

            return result;
        }
        //解析接口文件（INI格式）

        public static List<InterfaceFileConfig> ParseInterfaceFile(string filePath)
        {
            // 参数校验
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                throw new ArgumentNullException(nameof(filePath), "INI文件不存在或路径无效");
            }

            var configList = new List<InterfaceFileConfig>();
            InterfaceFileConfig? currentConfig = null;

            // 正则表达式匹配INI节名（[xxx]）
            var sectionRegex = new Regex(@"^\s*\[(?<section>.*?)\]\s*$", RegexOptions.Compiled);
            // 正则表达式匹配键值对（key=value）
            var keyValueRegex = new Regex(@"^\s*(?<key>[\w]+)\s*=\s*(?<value>.*?)\s*$", RegexOptions.Compiled);

            try
            {
                // 直接读取文件，使用 using 确保立即释放
                string content;
                using (var reader = new StreamReader(filePath, Encoding.UTF8))
                {
                    content = reader.ReadToEnd();
                } // 文件在这里就关闭了

                // 在内存中逐行解析
                using (var stringReader = new StringReader(content))
                {
                    string? line;
                    while ((line = stringReader.ReadLine()) != null)
                    {
                        // 跳过空行和注释行（以;或#开头）
                        if (string.IsNullOrWhiteSpace(line) || line.TrimStart().StartsWith(';') || line.TrimStart().StartsWith('#'))
                        {
                            continue;
                        }

                        // 匹配节名
                        var sectionMatch = sectionRegex.Match(line);
                        if (sectionMatch.Success)
                        {
                            // 创建新的配置对象
                            currentConfig = new InterfaceFileConfig
                            {
                                Path = sectionMatch.Groups["section"].Value.Trim(),
                                Body = string.Empty
                            };
                            configList.Add(currentConfig);
                            continue;
                        }

                        // 匹配键值对
                        var keyValueMatch = keyValueRegex.Match(line);
                        if (keyValueMatch.Success && currentConfig != null)
                        {
                            var key = keyValueMatch.Groups["key"].Value.ToLower();
                            var value = keyValueMatch.Groups["value"].Value;

                            // 映射到对应的属性
                            switch (key)
                            {
                                case "body":
                                    currentConfig.Body = value;
                                    break;
                                case "beginparamidx":
                                    if (int.TryParse(value, out int beginIdx))
                                    {
                                        currentConfig.BeginParamIdx = beginIdx;
                                    }
                                    else
                                    {
                                        throw new InvalidDataException($"节[{currentConfig.Path}]的beginParamIdx值[{value}]不是有效的整数");
                                    }
                                    break;
                                case "endparamidx":
                                    if (int.TryParse(value, out int endIdx))
                                    {
                                        currentConfig.EndParamIdx = endIdx;
                                    }
                                    else
                                    {
                                        throw new InvalidDataException($"节[{currentConfig.Path}]的endParamIdx值[{value}]不是有效的整数");
                                    }
                                    break;
                                case "jypjtype":
                                    currentConfig.JypjType = value;
                                    break;
                            }
                        }
                    }
                }

                // 校验配置完整性
                var invalidConfigs = configList.Where(c => string.IsNullOrWhiteSpace(c.Body) || c.Path == null).ToList();
                if (invalidConfigs.Count != 0)
                {
                    throw new InvalidDataException($"以下节配置不完整：{string.Join(",", invalidConfigs.Select(c => c.Path))}");
                }

                return configList;
            }
            catch (Exception ex)
            {
                throw new InvalidDataException("解析INI文件失败：" + ex.Message, ex);
            }
        }

        public static List<InterfaceFileConfig> ParseInterfaceFile222(string filePath)
        {
            var file = ReadFileToIFormFile(filePath);

            // 参数校验
            if (file == null || file.Length == 0)
            {
                throw new ArgumentNullException(nameof(file), "INI文件不能为空");
            }
            var configList = new List<InterfaceFileConfig>();
            InterfaceFileConfig? currentConfig = null;

            // 正则表达式匹配INI节名（[xxx]）
            var sectionRegex = new Regex(@"^\s*\[(?<section>.*?)\]\s*$", RegexOptions.Compiled);
            // 正则表达式匹配键值对（key=value）
            var keyValueRegex = new Regex(@"^\s*(?<key>[\w]+)\s*=\s*(?<value>.*?)\s*$", RegexOptions.Compiled);

            try
            {
                // 读取文件内容（使用UTF-8编码，可根据实际情况调整）
                using (var reader = new StreamReader(file.OpenReadStream(), Encoding.UTF8))
                {
                    string? line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        // 跳过空行和注释行（以;或#开头）
                        if (string.IsNullOrWhiteSpace(line) || line.TrimStart().StartsWith(';') || line.TrimStart().StartsWith('#'))
                        {
                            continue;
                        }

                        // 匹配节名
                        var sectionMatch = sectionRegex.Match(line);
                        if (sectionMatch.Success)
                        {
                            // 创建新的配置对象
                            currentConfig = new InterfaceFileConfig
                            {
                                Path = sectionMatch.Groups["section"].Value.Trim(),
                                Body = string.Empty
                            };
                            configList.Add(currentConfig);
                            continue;
                        }

                        // 匹配键值对
                        var keyValueMatch = keyValueRegex.Match(line);
                        if (keyValueMatch.Success && currentConfig != null)
                        {
                            var key = keyValueMatch.Groups["key"].Value.ToLower();
                            var value = keyValueMatch.Groups["value"].Value;

                            // 映射到对应的属性
                            switch (key)
                            {
                                case "body":
                                    currentConfig.Body = value;
                                    break;
                                case "beginparamidx":
                                    if (int.TryParse(value, out int beginIdx))
                                    {
                                        currentConfig.BeginParamIdx = beginIdx;
                                    }
                                    else
                                    {
                                        throw new InvalidDataException($"节[{currentConfig.Path}]的beginParamIdx值[{value}]不是有效的整数");
                                    }
                                    break;
                                case "endparamidx":
                                    if (int.TryParse(value, out int endIdx))
                                    {
                                        currentConfig.EndParamIdx = endIdx;
                                    }
                                    else
                                    {
                                        throw new InvalidDataException($"节[{currentConfig.Path}]的endParamIdx值[{value}]不是有效的整数");
                                    }
                                    break;
                                case "jypjtype":
                                    currentConfig.JypjType = value;
                                    break;
                            }
                        }
                    }
                }

                // 校验配置完整性
                var invalidConfigs = configList.Where(c => string.IsNullOrWhiteSpace(c.Body) || c.Path == null).ToList();
                if (invalidConfigs.Count != 0)
                {
                    throw new InvalidDataException($"以下节配置不完整：{string.Join(",", invalidConfigs.Select(c => c.Path))}");
                }

                return configList;
            }
            catch (Exception ex)
            {
                throw new InvalidDataException("解析INI文件失败：" + ex.Message, ex);
            }
        }
        // 辅助方法：将文件路径转换为IFormFile对象
        private static FormFile ReadFileToIFormFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                throw new ArgumentException("文件路径不能为空", nameof(filePath));

            if (!File.Exists(filePath))
                throw new FileNotFoundException($"文件不存在: {filePath}", filePath);

            try
            {
                var fileInfo = new FileInfo(filePath);

                // 4. 可选：限制文件大小（例如限制500MB）
                const long maxFileSize = 500 * 1024 * 1024; // 500MB
                if (fileInfo.Length > maxFileSize)
                    throw new InvalidOperationException($"文件过大: {fileInfo.Length} 字节，最大允许: {maxFileSize} 字节");

                var fileName = Path.GetFileName(filePath);
                var extension = Path.GetExtension(filePath).ToLowerInvariant();

                if (string.IsNullOrEmpty(extension))
                    throw new ArgumentException("文件必须包含扩展名", nameof(filePath));

                FileStream? stream = null;
                try
                {
                    stream = new FileStream(
                        filePath,
                        FileMode.Open,
                        FileAccess.Read,
                        FileShare.Read,
                        131072,  // 128KB缓冲区
                        FileOptions.SequentialScan
                    );
                }
                catch (UnauthorizedAccessException)
                {
                    throw new UnauthorizedAccessException($"无权限读取文件: {filePath}");
                }
                catch (IOException ex) when ((ex.HResult & 0xFFFF) == 32) // 32 = ERROR_SHARING_VIOLATION
                {
                    throw new IOException($"文件被其他进程占用: {filePath}", ex);
                }
                catch (IOException ex) when ((ex.HResult & 0xFFFF) == 80) // 80 = ERROR_FILE_EXISTS
                {
                    throw new IOException($"文件已存在（不应该发生）: {filePath}", ex);
                }
                catch (Exception ex)
                {
                    throw new IOException($"读取文件失败: {ex.Message}", ex);
                }

                // 7. 设置 ContentType
                var contentType = extension switch
                {
                    ".ini" => "text/plain",
                    ".csv" => "text/csv",
                    ".txt" => "text/plain",
                    ".json" => "application/json",
                    ".xml" => "application/xml",
                    ".cfg" or ".conf" => "text/plain",
                    ".jpg" or ".jpeg" => "image/jpeg",
                    ".png" => "image/png",
                    ".gif" => "image/gif",
                    ".pdf" => "application/pdf",
                    ".zip" => "application/zip",
                    ".doc" => "application/msword",
                    ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                    ".xls" => "application/vnd.ms-excel",
                    ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                    _ => "application/octet-stream"
                };

                // 8. 创建 FormFile
                return new FormFile(stream, 0, stream.Length, "file", fileName)
                {
                    Headers = new HeaderDictionary(),
                    ContentType = contentType,
                    ContentDisposition = $"form-data; name=\"file\"; filename=\"{fileName}\""
                };
            }
            catch (Exception ex) when (
                ex is ArgumentException ||
                ex is FileNotFoundException ||
                ex is UnauthorizedAccessException ||
                ex is IOException ||
                ex is InvalidOperationException)
            {
                // 已知异常直接抛出
                throw;
            }
            catch (Exception ex)
            {
                // 未知异常包装后抛出
                throw new InvalidOperationException($"处理文件时发生未知错误: {filePath}", ex);
            }
        }
        // 辅助方法：格式化文件大小
        private static string FormatFileSize(long bytes)
        {
            string[] sizes = { "B", "KB", "MB", "GB", "TB" };
            double len = bytes;
            int order = 0;
            while (len >= 1024 && order < sizes.Length - 1)
            {
                order++;
                len = len / 1024;
            }
            return $"{len:0.##} {sizes[order]}";
        }
        // 辅助方法：写入字段和分隔符
        private static void WriteField(StreamWriter writer, string value, char separator, bool isLast = false)
        {
            writer.Write(value ?? "");

            if (!isLast)
            {
                writer.Write(separator);
            }
            else
            {
                writer.WriteLine(); // 最后一个字段后换行
            }
        }
    }
}
