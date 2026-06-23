using Serilog;
using SPBody.Helpers;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using static SPBody.Helpers.EntityClass;
using ILogger = Serilog.ILogger;

namespace SPBody.Services
{
    public class BodyEncryptionService
    {
        private static readonly ILogger _logger = Log.ForContext<BodyEncryptionService>();
        
        public static async Task GenerateEncryptedFilesAsync(string operationId, List<InterfaceFileConfig> interfaceLines, List<ResponseResult> accountLines_plus, bool useDatSimplified, string sm4Key, string jypjKey, string caseName, int bodyEncThreads, string finalBodyType, bool onlyReadCache, CancellationToken cancellationToken)
        {
            _logger.Information($"[{operationId}] 开始加密");
            string progressStep = onlyReadCache ? "Body encryption[3/3]" : "Body encryption[6/7]";
            string casePath = Tools.GetScenePath(caseName);
            var writeTasks = new List<Task>();

            var parallelOptions = new ParallelOptions
            {
                MaxDegreeOfParallelism = bodyEncThreads,
                CancellationToken = cancellationToken
            };

            try
            {
                int apiCount = 0;
                int sumApi = interfaceLines.Count;

                //循环Api
                await Parallel.ForEachAsync(interfaceLines, parallelOptions, async (row, state) =>
                {
                    if (state.IsCancellationRequested)
                    {
                        _logger.Information($"[{operationId}] 检测到取消，停止处理");
                        throw new OperationCanceledException("操作被取消", state);
                    }

                    var interfaceApi = row;
                    var apiPath = interfaceApi.Path;
                    var apiBody = interfaceApi.Body;
                    var logInfoTag = $"[{operationId}] [包体加密] [{apiPath}]";

                    _logger.Information($"{logInfoTag} 用例路径：{casePath}");
                    _logger.Information($"{logInfoTag} 接口包体：{apiBody}");
                    try
                    {
                        if (string.IsNullOrWhiteSpace(apiPath) || string.IsNullOrWhiteSpace(apiBody))
                        {
                            var aneMsg = $"API Path is null | apiPath: '{apiPath}' | apiBody: '{apiBody}'";
                            _logger.Warning($"{logInfoTag} {aneMsg}");
                            await TaskProgress.FailAsync(progressStep, $"{aneMsg}");
                            throw new ArgumentNullException(aneMsg);
                        }

                        var beginParamIdx = interfaceApi.BeginParamIdx;
                        var endParamIdx = interfaceApi.EndParamIdx;
                        _logger.Information($"{logInfoTag} 加密范围：{beginParamIdx} ~ {endParamIdx}");
                        string jypjType = (interfaceApi.JypjType ?? "").Trim();

                        // 校验索引合法性
                        if (beginParamIdx < 0 || endParamIdx > accountLines_plus.Count || beginParamIdx > endParamIdx)
                        {
                            var aooreMsg = $"API路径[{apiPath}]的索引范围无效：begin={beginParamIdx}, end={endParamIdx}, 集合总数={accountLines_plus.Count}";
                            _logger.Warning($"{logInfoTag} {aooreMsg}");
                            await TaskProgress.FailAsync(progressStep, $"{aooreMsg}");
                            throw new ArgumentOutOfRangeException(aooreMsg);
                        }

                        // ✅ 先获取范围数据，再传入 BodyDataEncrypt
                        var count = endParamIdx - beginParamIdx + 1;
                        beginParamIdx--;  // 转换为0-based索引
                        
                        _logger.Information($"{logInfoTag} 包体加密开始");
                        Stopwatch sw = Stopwatch.StartNew();
                        var apiRequestDataList = EncryptRequestDataStream(
                            logInfoTag,
                            accountLines_plus,  // 传入的是子范围列表
                            beginParamIdx,
                            count,
                            bodyEncThreads,
                            useDatSimplified,
                            sm4Key,
                            jypjKey,
                            apiPath,
                            apiBody,
                            jypjType,
                            finalBodyType,
                            cancellationToken);
                        sw.Stop();

                        _logger.Information($"{logInfoTag} 包体加密结束 | 耗时：{sw.Elapsed.TotalSeconds:F3}s | 预加密：{count} | 已加密xxx");//apiRequestDataList.Count

                        if (apiRequestDataList == null)
                        {
                            _logger.Error($"{logInfoTag} 加密结果为空");
                            await TaskProgress.FailAsync(progressStep, "加密结果为空");
                            throw new ArgumentNullException("加密结果为空");
                        }
                        /*写Dat文件*/
                        try
                        {
                            var startTime = DateTime.Now;
                            await FileService.WriteDatFileOptimized(operationId, caseName, apiPath, apiRequestDataList);
                            var endTime = DateTime.Now;
                            string datFilename = Tools.UrlToFilename(apiPath);
                            int currentApi = Interlocked.Increment(ref apiCount); // 使用原子操作
                            var timeSinceLastUpdate = endTime - startTime;
                            await TaskProgress.UpdateAsync(progressStep, $"GeneratedFile[{currentApi}/{sumApi}]：{datFilename} | Time: {timeSinceLastUpdate.TotalSeconds:F0}s");
                        }
                        catch (Exception ex)
                        {
                            // 记录异常，避免静默失败
                            _logger.Error($"生成文件失败：{ex.Message}");
                            await TaskProgress.FailAsync(progressStep, ex.Message);
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        _logger.Warning($"{logInfoTag} 操作已被用户取消");
                        await TaskProgress.CancelAsync(progressStep);
                        throw;
                    }
                    catch (Exception ex)
                    {
                        _logger.Error($"{logInfoTag} 处理失败 | API路径：{apiPath} | 异常：{ex.Message}", ex);
                        await TaskProgress.FailAsync(progressStep, $"异常：{ex.Message}");
                        throw;
                    }

                });
            }
            catch (OperationCanceledException)
            {
                _logger.Warning($"[{operationId}] [包体加密] 操作已被用户取消");
                await TaskProgress.CancelAsync(progressStep);
                throw;
            }
            catch (Exception ex)
            {
                _logger.Error($"[{operationId}] [包体加密] 执行失败 | 异常：{ex.Message}");
                await TaskProgress.FailAsync(progressStep, $"异常：{ex.Message}");
                throw;
            }
        }

        // 使用 IAsyncEnumerable 实现流式加密，减少内存占用
        private static async IAsyncEnumerable<ApiRequestData> EncryptRequestDataStream(
            string logInfoTag,
            List<ResponseResult> accountLines,  // 原始数据还在内存中
            int startIndex,
            int count,
            int bodyEncThreads,
            bool useDatSimplified,
            string sm4Key,
            string jypjKey,
            string apiPath,
            string apiBody,
            string jypjType,
            string finalBodyType,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            var Sm4ctx = SM4UTIL.Set_Encrypt_ECB_ctx(sm4Key);

            if (accountLines == null || accountLines.Count == 0 || count <= 0)
                yield break;

            int endIndex = Math.Min(startIndex + count, accountLines.Count);

            // 使用信号量控制并发度，而不是 Parallel.ForEach
            using var semaphore = new SemaphoreSlim(bodyEncThreads);
            var tasks = new List<Task<ApiRequestData?>>();

            for (int i = startIndex; i < endIndex; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                int index = i; // 捕获变量
                await semaphore.WaitAsync(cancellationToken);

                var task = Task.Run(() =>
                {
                    try
                    {
                        return ProcessSingleItem(
                            accountLines[index], logInfoTag, useDatSimplified,
                            sm4Key, jypjKey, apiPath, apiBody, jypjType,
                            finalBodyType, Sm4ctx);
                    }
                    finally
                    {
                        semaphore.Release();
                    }
                }, cancellationToken);

                tasks.Add(task);

                // 每完成一批，立即 yield return
                if (tasks.Count >= bodyEncThreads)
                {
                    var completed = await Task.WhenAny(tasks);
                    tasks.Remove(completed);
                    var result = await completed;
                    if (result != null)
                        yield return result;
                }
            }

            // 处理剩余的任务
            foreach (var task in tasks)
            {
                var result = await task;
                if (result != null)
                    yield return result;
            }
        }

        // 提取单条处理逻辑
        private static ApiRequestData? ProcessSingleItem(
            ResponseResult row,
            string logInfoTag,
            bool useDatSimplified,
            string sm4Key,
            string jypjKey,
            string apiPath,
            string apiBody,
            string jypjType,
            string finalBodyType,
            SM4_Context Sm4ctx)
        {


            if (row == null) return null;

            if (string.IsNullOrEmpty(row.Khbz) ||
                string.IsNullOrEmpty(row.Jymm) ||
                string.IsNullOrEmpty(row.Yybdm))
                return null;

            const string ExpireSeconds = "86400";
            //1为最小单位。设置为0，会导致解密失败
            const string ExpiredSeconds = "1";

            try
            {
                string khbz = row.Khbz;
                string yybdn = row.Yybdm;
                string jypj;

                if (string.IsNullOrEmpty(jypjType))
                {
                    jypj = row.Jypj ?? "";
                }
                else if (jypjType == "noTicket")
                {
                    jypj = Protobuf.ProtobufSm4Base64(jypjKey, row.Khbz, row.Khdm, row.Jymm, ExpireSeconds, "")[1];
                }
                else if (jypjType == "isExpired")//只能有过期，不能为空
                {
                    jypj = Protobuf.ProtobufSm4Base64(jypjKey, row.Khbz, row.Khdm, row.Jymm, ExpiredSeconds, row.Ticket)[1];
                }
                else
                {
                    jypj = row.Jypj ?? "";
                }



                string plaintextBody = BodyFieldReplace.ApiBody(apiBody, row);
                if (string.IsNullOrEmpty(plaintextBody)) return null;

                string ciphertextBody = string.Empty;
                string msgid = string.Empty;
                string appsign = string.Empty;
                string plaintextFinalBody = string.Empty;
                string ciphertextFinalBody = string.Empty;

                if (finalBodyType == "ciphertext")
                {
                    string encryptedBody = SM4UTIL.Encrypt_ECB2(plaintextBody, Sm4ctx);
                    ciphertextBody = $"{{\"cTxt\":\"{encryptedBody}\"}}";
                    msgid = Guid.NewGuid().ToString("D").ToUpper();
                    appsign = SM4UTIL.GenerateAppSign(apiPath, msgid, ciphertextBody);
                    ciphertextFinalBody = ciphertextBody;
                }
                else if (finalBodyType == "plaintext")
                {
                    plaintextFinalBody = plaintextBody;
                }
                else
                {
                    plaintextFinalBody = plaintextBody;
                    ciphertextFinalBody = ciphertextBody;
                }

                return new ApiRequestData
                {
                    Khbz = useDatSimplified ? "" : row.Khbz,
                    Yybdm = useDatSimplified ? "" : row.Yybdm,
                    Jypj = useDatSimplified ? "" : jypj,
                    Body0 = plaintextFinalBody,
                    Body1 = ciphertextFinalBody,
                    Msgid = msgid,
                    Appsign = appsign,
                };
            }
            catch (Exception ex)
            {
                _logger.Warning($"{logInfoTag} Fail: {row?.Khbz}, {ex.Message}");
                return null;
            }
        }
    }
}
