using Serilog;
using SPBody.Services;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Text.Json;
using static SPBody.Helpers.EntityClass;
using ILogger = Serilog.ILogger;

namespace SPBody.Helpers
{
    public class TicketRequestProcessor
    {
        private static readonly ILogger _logger = Log.ForContext<TicketRequestProcessor>();

        // 线程安全的集合，用于存储响应结果
        private readonly ConcurrentBag<ResponseResult> _results = [];
        private readonly object _lockObj = new();
        // 使用单例HttpClient，但要根据系统类型创建不同的实例
        private static readonly HttpClient _httpClient = CreateHttpClient();

        // 创建标准 HttpClient
        private static HttpClient CreateHttpClient()
        {
            try
            {
                // 设置 TLS 1.2 和 1.3
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls13;
                int maxConnectionsPerServer = 1000;
                int pooledConnectionLifetime = 5;
                int pooledConnectionIdleTimeout = 60;
                bool connectionClose = false;
                int timeout = 30;
                _logger.Information("[********] [HTTP配置] TLS配置: {msg}", ServicePointManager.SecurityProtocol);
                _logger.Information("[********] [HTTP配置] 最大连接数：{msg}", maxConnectionsPerServer);
                _logger.Information("[********] [HTTP配置] 请求长连接：{msg}", connectionClose ? "否" : "是");
                _logger.Information("[********] [HTTP配置] 连接生命周期：{msg}s", pooledConnectionLifetime);
                _logger.Information("[********] [HTTP配置] 连接空闲超时：{msg}s", pooledConnectionIdleTimeout);
                _logger.Information("[********] [HTTP配置] 请求超时时间：{msg}s", timeout);

                //HttpClientHandler
                var handler = new SocketsHttpHandler
                {
                    AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
                    MaxConnectionsPerServer = maxConnectionsPerServer,

                    PooledConnectionLifetime = TimeSpan.FromSeconds(pooledConnectionLifetime),
                    PooledConnectionIdleTimeout = TimeSpan.FromSeconds(pooledConnectionIdleTimeout),

                    UseProxy = false,
                    SslOptions = new System.Net.Security.SslClientAuthenticationOptions
                    {
                        RemoteCertificateValidationCallback = (sender, certificate, chain, errors) => true
                    }
                };
                return new HttpClient(handler)
                {
                    DefaultRequestHeaders =
                    {
                        ConnectionClose = connectionClose,
                    },
                    Timeout = TimeSpan.FromSeconds(timeout)
                };
            }
            catch (Exception ex)
            {
                var errMsg = $"[********] [HTTP配置] 创建标准 HttpClient 失败: {ex.Message}";
                _logger.Error($"{errMsg}");
                TaskProgress.FailAsync("取TICKET", $"{$"HTTP配置{errMsg}"}").GetAwaiter().GetResult();
                throw ;
                // 如果都失败，返回最简单的 HttpClient
                //return new HttpClient();
            }
        }


        /// <summary>
        /// 异步处理
        /// </summary>
        public static async Task<List<GetTicketRequestData>> GenerateAsync(string operationId, string caseName, List<ParameterFileConfig> accountLines, string sm4Key, string getTicketBodyType, CancellationToken cancellationToken)
        {
            var step = "Body encryption";
            var logInfoTag = $"[{operationId}] [{step}]";
            var concurrentBag = new ConcurrentBag<GetTicketRequestData>();

            const string ApiPath = "/api/trade/ptjy/zhyw/hqpj";
            const string agent = "ios-9.5.1.2";

            try
            {
                // 参数验证
                ArgumentNullException.ThrowIfNull(accountLines);
                ArgumentException.ThrowIfNullOrEmpty(sm4Key);
                ArgumentException.ThrowIfNullOrEmpty(getTicketBodyType);

                // 前置校验：空集合直接返回
                if (accountLines.Count == 0)
                {
                    throw new ArgumentException("账号信息不存在！");
                }


                var Sm4ctx = SM4UTIL.Set_Encrypt_ECB_ctx(sm4Key);

                // 计算并行度
                int coreCount = Environment.ProcessorCount;
                int maxParallelism = coreCount - 2;
                var parallelismInfo = $"CPU count：{coreCount}，Parallelism：{maxParallelism}";
                _logger.Information($"{logInfoTag} {parallelismInfo}");
                await TaskProgress.UpdateAsync(step, $"{parallelismInfo}");

                var parallelOptions = new ParallelOptions
                {
                    MaxDegreeOfParallelism = maxParallelism,
                    CancellationToken = cancellationToken
                };

                // 使用 Task.StartAsync 将并行操作放到线程池
                await Task.Run(() =>
                {
                    Parallel.ForEach(accountLines, parallelOptions, (row, state) =>
                    {
                        try
                        {
                            // 检查取消请求
                            if (cancellationToken.IsCancellationRequested)
                            {
                                _logger.Information($"{logInfoTag} 检测到取消，停止循环");
                                state.Break();
                                return;
                            }

                            // 跳过空行和无效数据
                            if (row == null) return;

                            if (string.IsNullOrEmpty(row.Khbz) ||
                                string.IsNullOrEmpty(row.Jymm) ||
                                string.IsNullOrEmpty(row.Khdm) ||
                                string.IsNullOrEmpty(row.Yybdm))
                                return;

                            // 生成原始请求体
                            string khbz = row.Khbz;
                            string jymm = row.Jymm;
                            string khdm = row.Khdm;
                            string yybdm = row.Yybdm;
                            string plaintextBody = BodyFieldReplace.BuildHqpjBody(khbz, jymm, khdm, yybdm);

                            if (string.IsNullOrEmpty(plaintextBody))
                                return;

                            string appsign = string.Empty;
                            string msgid = string.Empty;
                            string finalBody;

                            if (getTicketBodyType == "ciphertext")
                            {
                                // SM4加密
                                string encryptedBody = SM4UTIL.Encrypt_ECB(plaintextBody, Sm4ctx);
                                finalBody = $"{{\"cTxt\":\"{encryptedBody}\"}}";

                                // 生成唯一标识和签名
                                msgid = Guid.NewGuid().ToString("D").ToUpper();
                                appsign = SM4UTIL.GenerateAppSign(ApiPath, msgid, finalBody);
                            }
                            else
                            {
                                finalBody = plaintextBody;
                            }

                            // 添加到线程安全集合
                            concurrentBag.Add(new GetTicketRequestData
                            {
                                Appsign = appsign,
                                Msgid = msgid,
                                Agent = agent,
                                Body = finalBody,
                                Khbz = khbz,
                                Jymm = jymm,
                                Khdm = khdm,
                                Gddm = row.Gddm,
                                Yybdm = yybdm,
                                Jysdm = row.Jysdm,
                                Yhdm = row.Yhdm,
                                Khbz_c = row.Khbz_c,
                                Jymm_c = row.Jymm_c,
                                Khdm_c = row.Khdm_c
                            });
                        }
                        catch (Exception ex)
                        {
                            _logger.Warning($"{logInfoTag} 处理账户 {row?.Khbz} 失败: {ex.Message}");
                        }
                    });
                }, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                _logger.Information($"{logInfoTag} 操作被取消");
                await TaskProgress.CancelAsync(step);
                throw;
            }
            catch (ArgumentException ex)  // ✅ 专门捕获参数异常
            {
                _logger.Error($"{logInfoTag} 参数错误: {ex.Message}");
                await TaskProgress.FailAsync(step, $"参数错误：{ex.Message}");
                throw;
            }
            catch (AggregateException aex)
            {
                foreach (var ex in aex.InnerExceptions)
                {
                    _logger.Error($"{logInfoTag} 并行异常: {ex.Message}");
                }
                await TaskProgress.FailAsync(step, $"并行异常：{aex.Message}");
                throw;
            }
            catch (Exception ex)  //
            {
                _logger.Error($"{logInfoTag} 未知错误: {ex.Message}");
                await TaskProgress.FailAsync(step, $"未知错误：{ex.Message}");
                throw;
            }
            return [.. concurrentBag];
        }
        //同步处理
        
        public static List<GetTicketRequestData> Generate(List<ParameterFileConfig> accountLines, string sm4Key, string getTicketBodyType, CancellationToken cancellationToken = default)
        {
            var Sm4ctx = SM4UTIL.Set_Encrypt_ECB_ctx(sm4Key);
            // 前置校验：空集合直接返回，避免无效处理
            if (accountLines == null || accountLines.Count == 0)
            {
                return [];
            }
            var concurrentBag = new ConcurrentBag<GetTicketRequestData>();

            // 3. 配置并行选项：控制最大并行度（关键性能优化）
            var parallelOptions = new ParallelOptions
            {
                // 并行度=CPU核心数*2（经验值），避免线程过多导致上下文切换
                //MaxDegreeOfParallelism = Math.Min(Environment.ProcessorCount * 2, 8),
                MaxDegreeOfParallelism = Environment.ProcessorCount - 2,
                // 允许取消（可选，根据业务需求）
                CancellationToken = CancellationToken.None
            };
            const string ApiPath = "/api/trade/ptjy/zhyw/hqpj";
            const string agent = "ios-9.5.1.2";
            Parallel.ForEach(accountLines, parallelOptions, (row, state) =>
            {
                try
                {
                    //cancellationToken.ThrowIfCancellationRequested();
                    if (cancellationToken.IsCancellationRequested)
                    {
                        Console.WriteLine($"HTTP 检测到取消，停止循环");
                        state.Break();
                        return;
                    }
                    // 跳过空行，避免空引用异常
                    if (row == null) return;
                    // 1. 快速路径检查
                    if (string.IsNullOrEmpty(row.Khbz) ||
                        string.IsNullOrEmpty(row.Jymm) ||
                        string.IsNullOrEmpty(row.Khdm) ||
                        string.IsNullOrEmpty(row.Yybdm))
                        return;

                    // Step1. 生成原始请求体
                    string khbz = row.Khbz;
                    string jymm = row.Jymm;
                    string khdm = row.Khdm;
                    string yybdm = row.Yybdm;
                    string plaintextBody = BodyFieldReplace.BuildHqpjBody(khbz, jymm, khdm, yybdm);

                    if (string.IsNullOrEmpty(plaintextBody)) { return; }

                    string appsign = string.Empty;
                    string msgid = string.Empty;
                    string ciphertextBody = string.Empty;
                    string finalBody;

                    if (getTicketBodyType == "ciphertext")
                    {
                        // Step2. SM4加密并封装成JSON格式
                        string encryptedBody = SM4UTIL.Encrypt_ECB(plaintextBody, Sm4ctx);
                        finalBody = $"{{\"cTxt\":\"{encryptedBody}\"}}";

                        // Step3. 生成唯一标识和签名
                        msgid = Guid.NewGuid().ToString("D").ToUpper();
                        appsign = SM4UTIL.GenerateAppSign(ApiPath, msgid, finalBody);
                    }
                    else
                    {
                        finalBody = plaintextBody;
                    }

                    // Step4. 添加到线程安全集合
                    concurrentBag.Add(new GetTicketRequestData
                    {
                        Appsign = appsign,
                        Msgid = msgid,
                        Agent = agent,
                        Body = finalBody,
                        Khbz = khbz,
                        Jymm = jymm,
                        Khdm = khdm,
                        Gddm = row.Gddm,
                        Yybdm = yybdm,
                        Jysdm = row.Jysdm,
                        Yhdm = row.Yhdm,
                        Khbz_c = row.Khbz_c,
                        Jymm_c = row.Jymm_c,
                        Khdm_c = row.Khdm_c
                    });
                }
                catch (Exception ex)
                {
                    //logger.LogError(ex, "处理账户 {Khbz} 的票据请求失败", row?.Khbz);
                    // 或者重新包装异常
                    Console.WriteLine($"处理账户 {row?.Khbz} 失败", ex);
                }
            });
            return [.. concurrentBag];
        }

        public async Task<List<ResponseResult>> ProcessTicketRequestsAsync(    string operationId,    string caseName,    List<GetTicketRequestData> requestDataList,    int threadCount,    string reqquestIp,    string reqquestPort,    CancellationToken cancellationToken)
        {
            var logInfoTag = $"[{operationId}] [取TICKET]";
            var stopwatch = Stopwatch.StartNew();
            string reqquestUri = $"https://{reqquestIp}:{reqquestPort}/api/trade/ptjy/zhyw/hqpj";

            _logger.Information($"{logInfoTag} 开始处理 {requestDataList.Count} 个请求，并发数: {threadCount}");

            var progress = new ProgressTracker(requestDataList.Count);
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

            // ✅ 修改：先检查取消状态，再决定是否启动进度任务
            Task progressTask = Task.CompletedTask;
            if (!cancellationToken.IsCancellationRequested)
            {
                progressTask = ShowProgressAsync(operationId, caseName, progress, cts.Token);
            }
            else
            {
                _logger.Warning($"{logInfoTag} 已收到取消信号，跳过启动进度显示");
            }

            using var semaphore = new SemaphoreSlim(threadCount);

            var processedCount = 0;
            var cancelledCount = 0;
            var cancellationRegistered = false;

            // ✅ 注册取消回调，只记录一次
            using var registration = cancellationToken.Register(() =>
            {
                if (!cancellationRegistered)
                {
                    cancellationRegistered = true;
                    _logger.Warning($"{logInfoTag} 收到取消信号，停止接收新请求");
                }
            });

            var tasks = requestDataList.Select(async requestData =>
            {
                // ✅ 如果已取消，静默跳过，不记录日志
                if (cancellationRegistered || cancellationToken.IsCancellationRequested)
                {
                    Interlocked.Increment(ref cancelledCount);
                    return;
                }

                try
                {
                    await semaphore.WaitAsync(cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    Interlocked.Increment(ref cancelledCount);
                    return;
                }

                try
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        Interlocked.Increment(ref cancelledCount);
                        return;
                    }

                    await ProcessRequestAsync(operationId, requestData, reqquestUri, progress, cts.Token);
                    Interlocked.Increment(ref processedCount);
                }
                catch (OperationCanceledException)
                {
                    Interlocked.Increment(ref cancelledCount);
                    // ✅ 不记录日志，避免刷屏
                }
                finally
                {
                    semaphore.Release();
                }
            }).ToList();

            try
            {
                await Task.WhenAll(tasks);
            }
            catch (OperationCanceledException)
            {
                // ✅ 只记录一次整体取消
                if (!cancellationRegistered)
                {
                    _logger.Information($"{logInfoTag} 整体处理被取消");
                }
            }

            // 停止进度显示（只有启动了才需要停止）
            if (!progressTask.IsCompleted)
            {
                cts.Cancel();
                try { await progressTask; } catch (OperationCanceledException) { }
            }

            stopwatch.Stop();

            // ✅ 在最终日志中汇总取消信息
            if (cancelledCount > 0)
            {
                _logger.Information(
                    "{LogInfoTag} 处理完成！总数: {Total}, 成功: {Ok}, 取消: {Cancelled}, 耗时: {Elapsed:F2}秒",
                    logInfoTag,
                    requestDataList.Count,
                    _results.Count,
                    cancelledCount,
                    stopwatch.Elapsed.TotalSeconds);
            }
            else
            {
                _logger.Information(
                    "{LogInfoTag} 处理完成！总数: {Total}, 成功: {Ok}, 耗时: {Elapsed:F2}秒, 速度: {Speed:F0}请求/秒",
                    logInfoTag,
                    requestDataList.Count,
                    _results.Count,
                    stopwatch.Elapsed.TotalSeconds,
                    processedCount / stopwatch.Elapsed.TotalSeconds);
            }

            return [.. _results];
        }

        private async Task ProcessRequestAsync(string operationId,GetTicketRequestData requestData, string reqquestUri, ProgressTracker progress, CancellationToken cancellationToken)
        {
            try
            {
                // 1. 首先检查是否已经被取消
                cancellationToken.ThrowIfCancellationRequested();

                // 创建请求消息
                using var request = new HttpRequestMessage(HttpMethod.Post, reqquestUri);

                // 设置请求头
                request.Headers.Add("msgid", requestData.Msgid);
                request.Headers.Add("appsign", requestData.Appsign);
                request.Headers.Add("agent", requestData.Agent);

                // 添加 User-Agent 头
                request.Headers.UserAgent.ParseAdd("SPBody/1.0");

                // 添加 Accept 头
                request.Headers.Accept.ParseAdd("application/json");

                // 设置请求内容
                request.Content = new StringContent(requestData.Body, System.Text.Encoding.UTF8, "application/json");

                // 发送请求
                //var response = await _httpClient.SendAsync(request);
                var response = await _httpClient.SendAsync(request, cancellationToken);

                // 3. 再次检查取消
                cancellationToken.ThrowIfCancellationRequested();

                // 确保响应成功
                response.EnsureSuccessStatusCode();

                // 读取响应
                //var responseBody = await response.Content.ReadAsStringAsync();
                var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);

                string ticket = ParseTicket(responseBody);

                var result = new ResponseResult
                {
                    Khbz = requestData.Khbz,
                    Jymm = requestData.Jymm,
                    Khdm = requestData.Khdm,
                    Gddm = requestData.Gddm,
                    Yybdm = requestData.Yybdm,
                    Jysdm = requestData.Jysdm,
                    Yhdm = requestData.Yhdm,
                    Khbz_c = requestData.Khbz_c,
                    Jymm_c = requestData.Jymm_c,
                    Khdm_c = requestData.Khdm_c,
                    Ticket = ticket,
                    IsSuccess = true
                };
                lock (_lockObj)
                {
                    // 5. 再次检查取消（防止在等待锁的过程中被取消）
                    cancellationToken.ThrowIfCancellationRequested();
                    // 存储结果
                    _results.Add(result);
                }
                progress.Increment();
                // 输出成功信息
                //Console.WriteLine($"请求成功: {requestData.msgid}");
            }
            catch (OperationCanceledException)
            {
                // 6. 处理取消异常
                _logger.Information($"[{operationId}] [取TICKET] 请求被取消");
                //throw;
            }
            catch (HttpRequestException hre)
            {
                _logger.Warning($"[{operationId}] [取TICKET] [HTTP请求] 请求异常：{hre.Message}");
                if (hre.InnerException != null)
                {
                    _logger.Warning($"[{operationId}] [取TICKET] [HTTP请求] 请求内部异常：{hre.InnerException.Message}");
                }
            }
            catch (Exception ex)
            {
                _logger.Warning($"[{operationId}] [取TICKET] [HTTP请求] 处理异常: {requestData.Khbz} | {reqquestUri} | {ex.Message}");
            }
        }

        public static async Task<string> ProcessRequestAsync(GetTicketRequestData requestData, string reqquestUri)
        {
            try
            {
                // 创建请求消息
                using var request = new HttpRequestMessage(HttpMethod.Post, reqquestUri);

                // 设置请求头
                request.Headers.Add("msgid", requestData.Msgid);
                request.Headers.Add("appsign", requestData.Appsign);
                request.Headers.Add("agent", requestData.Agent);

                // 添加 User-Agent 头
                //request.Headers.UserAgent.ParseAdd("SPBody/1.0");

                // 添加 Accept 头
                request.Headers.Accept.ParseAdd("application/json");

                request.Headers.Host = "sjzqshlt.csc108.com"; 

                // 设置请求内容
                request.Content = new StringContent(requestData.Body, System.Text.Encoding.UTF8, "application/json");

                // 发送请求
                var response = await _httpClient.SendAsync(request);

                // 确保响应成功
                response.EnsureSuccessStatusCode();

                // 读取响应
                var responseBody = await response.Content.ReadAsStringAsync();

                string ticket = ParseTicket(responseBody);
                return ticket;
            }
            catch (HttpRequestException hre)
            {
                _logger.Warning($"[取TICKET] [HTTP请求] 请求异常：{hre.Message}");
                if (hre.InnerException != null)
                {
                    _logger.Warning($"[取TICKET] [HTTP请求] 请求内部异常：{hre.InnerException.Message}");
                }
                return hre.Message;
            }
            catch (Exception ex)
            {
                _logger.Warning($"[取TICKET] [HTTP请求] 处理异常: {requestData.Khbz} | {reqquestUri} | {ex.Message}");
                return ex.Message;
            }
        }

        private static string ParseTicket(string responseBody)
        {
            try
            {
                using JsonDocument doc = JsonDocument.Parse(responseBody);

                // 检查是否存在list属性
                if (!doc.RootElement.TryGetProperty("list", out JsonElement listElement))
                {
                    throw new KeyNotFoundException($"JSON中缺少'list'属性：{responseBody}");
                }

                // 检查list是否是数组且至少有一个元素
                if (listElement.ValueKind != JsonValueKind.Array)
                {
                    throw new FormatException($"'list'属性不是数组类型：{responseBody}");
                }

                if (listElement.GetArrayLength() == 0)
                {
                    throw new InvalidOperationException($"'list'数组为空：{responseBody}");
                }

                // 获取第一个元素
                JsonElement firstItem = listElement[0];

                // 检查是否存在ticket属性
                if (!firstItem.TryGetProperty("ticket", out JsonElement ticketElement))
                {
                    throw new KeyNotFoundException($"list[0]中缺少'ticket'属性：{responseBody}");
                }

                // 获取ticket值

               //string ticketValue = ticketElement.GetString();
                string ticketValue = ticketElement.GetString() ?? "";

                // 检查ticket是否为空
                if (string.IsNullOrEmpty(ticketValue))
                {
                    throw new InvalidOperationException($"ticket值为空或null：{responseBody}");
                }

                return ticketValue;
            }
            catch (JsonException ex)
            {
                throw new FormatException($"JSON格式无效：{responseBody}", ex);
            }
            catch (Exception ex)
            {
                throw new FormatException($"解析响应时出错：{responseBody}", ex);
            }
        }

        private static async Task ShowProgressAsync(string operationId,string caseName, ProgressTracker progress, CancellationToken cancellationToken)
        {
            var logInfoTag = $"[{operationId}] [取TICKET]";
            var lastCompleted = 0;
            var lastTime = DateTime.UtcNow;

            while (!cancellationToken.IsCancellationRequested && !progress.IsCompleted)
            {
                await Task.Delay(3000, cancellationToken).ConfigureAwait(false);

                var current = progress.Completed;
                var currentTime = DateTime.UtcNow;

                var speed = (current - lastCompleted) / (currentTime - lastTime).TotalSeconds;
                var percentage = (double)current / progress.Total * 100;
                var remaining = progress.Total - current;
                var eta = speed > 0 ? TimeSpan.FromSeconds(remaining / speed) : TimeSpan.Zero;

                var outMsg = $"Progress: {current}/{progress.Total} ({percentage:F1}%) | Speed: {speed:F0}/s | Pending: {remaining} | ETA: {eta:mm\\:ss}";
                _logger.Information($"{logInfoTag} {outMsg}");

                await TaskProgress.UpdateAsync("Get ticket[4/7]", outMsg);

                lastCompleted = current;
                lastTime = currentTime;
            }
        }
    }

    public class ProgressTracker(int total)
    {
        private int _completed;
        public int Total { get; } = total;
        public int Completed => _completed;
        public bool IsCompleted => _completed >= Total;

        public void Increment() => Interlocked.Increment(ref _completed);
    }
}