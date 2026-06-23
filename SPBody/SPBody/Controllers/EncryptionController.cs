using DocumentFormat.OpenXml.Office2016.Excel;
using DocumentFormat.OpenXml.Spreadsheet;
using Microsoft.AspNetCore.Mvc;
using Org.BouncyCastle.Asn1.Ocsp;
using ScottPlot.MultiplotLayouts;
using Serilog;
using SixLabors.ImageSharp.Drawing;
using SPBody.Helpers;
using SPBody.Models;
using SPBody.Services;
using static SkiaSharp.HarfBuzz.SKShaper;
using static SPBody.Helpers.EntityClass;
using ILogger = Serilog.ILogger;
using RouteAttribute = Microsoft.AspNetCore.Mvc.RouteAttribute;

namespace SPBody.Controllers
{
    [ApiController]
    [Route("api")]  // 路由
    public class EncryptionController : ControllerBase
    {
        private static readonly ILogger _logger = Log.ForContext<EncryptionController>();

        // 限制后台任务并发数，避免资源耗尽
        private static readonly SemaphoreSlim _sharedSemaphore = new(1,1);
        // logs 任务管理
        private static CancellationTokenSource? _logsCts;
        private static Task? _logsTask;
        private static readonly object _logsLock = new();

        // body 任务管理
        private static CancellationTokenSource? _bodyCts;
        private static Task? _bodyTask;
        private static readonly object _bodyLock = new();

        private readonly TimeSpan _cancellationTimeout = TimeSpan.FromSeconds(30);


        [HttpPost("logs/encryption/start")]
        public async Task<IActionResult> StartHisTask([FromBody] LogsEncryptRequest request)
        {
            Tools.OutputRequestInfo(Request, request);
            // 工作日锁
            if (ConfigInfo.WeekdayLocked())
            {
                int mondayBased = Tools.GetWeekdayNumber();
                if (mondayBased <= 5 && request.UseCache == false)
                {
                    return ApiResponse.Fail("周一至周五全天禁止访问Ticket！").ToActionResult();
                }
            }

            // 检查是否有其他任务在运行
            if (!await _sharedSemaphore.WaitAsync(0))
            {
                _logger.Warning("已有任务（logs或body）正在执行，请稍后再试");
                return ApiResponse.Fail("已有任务正在执行，请稍后再试").ToActionResult();
            }

            try
            {
                var useCache = request.UseCache;
                var outputFiles = request.OutputFiles;
                await HistoryLogService.CheckEnvAsync();

                // 创建取消令牌
                var cts = new CancellationTokenSource();

                lock (_logsLock)
                {
                    // 取消之前的任务（如果有）
                    _logsCts?.Cancel();
                    _logsCts?.Dispose();

                    _logsCts = cts;
                    // 启动任务并保存引用
                    _logsTask = Task.Run(() => HistoryLogService.HisStart(useCache, outputFiles, cts.Token, () =>
                    {
                        SafeReleaseSharedSemaphore("HisTaskCompleted");
                        lock (_logsLock)
                        {
                            _logsCts = null;
                            _logsTask = null;
                        }
                    }));
                }

                return ApiResponse.Ok(message: "历史日志加密任务已启动").ToActionResult();
            }
            catch (Exception ex)
            {
                _sharedSemaphore.Release();
                return ApiResponse.Fail($"启动失败: {ex.Message}").ToActionResult();
            }
        }

        [HttpPost("logs/encryption/stop")]
        public async Task<IActionResult> StopHisTask()
        {
            Tools.OutputRequestInfo(Request);
            CancellationTokenSource? ctsToStop = null;
            Task? taskToWait = null;

            lock (_logsLock)
            {
                if (_logsCts == null)
                {
                    return ApiResponse.Ok(message: "没有正在运行的任务").ToActionResult();
                }
                ctsToStop = _logsCts;
                taskToWait = _logsTask;
            }

            try
            {
                ctsToStop.Cancel();
                _logger.Information("日志任务取消信号已发送");

                if (taskToWait != null)
                {
                    var completedTask = await Task.WhenAny(taskToWait, Task.Delay(_cancellationTimeout));
                    if (completedTask != taskToWait)
                    {
                        _logger.Warning("日志任务停止超时");
                    }
                }

                SafeReleaseSharedSemaphore("His");
                return ApiResponse.Ok(message: "任务已停止").ToActionResult();
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "终止任务时发生异常");
                return ApiResponse.Fail($"终止任务时发生异常：{ex.Message}").ToActionResult();
            }
            finally
            {
                lock (_logsLock)
                {
                    _logsCts = null;
                    _logsTask = null;
                }
            }
        }

        [HttpGet("logs/encryption/status")]
        public async Task<IActionResult> GetTaskStatusAsync()
        {
            Tools.OutputRequestInfo(Request);
            //var status = HistoryLogService.GetTaskStatus();
            //return ApiResponse.Ok(message:status.GetEnumMemberValue()).ToActionResult();
            //return ApiResponse<object>.Ok(TaskProgress.Status()).ToActionResult();
            var status = await TaskProgress.Status();
            //return ApiResponse<object>.Ok(data:status,message: "任务状态获取成功").ToActionResult();
            return Ok(status);
        }



        /// <summary>
        /// 获取Ticket
        /// </summary>
        [HttpPost("body/encryption/start")]
        public async Task<IActionResult> Start([FromBody] BodyEncryptRequest request)
        {
            Tools.OutputRequestInfo(Request, request);
            string operationId = Tools.GetOperationId();
            var currentRequestPath = Request.Path;
            string logInfoTag = $"[{operationId}] [{currentRequestPath}]";

            // 工作日锁
            if (ConfigInfo.WeekdayLocked())
            {
                int mondayBased = Tools.GetWeekdayNumber();
                if (mondayBased <= 5 && request.UseCache == false)
                {
                    return ApiResponse.Fail("周一至周五全天禁止访问Ticket！").ToActionResult();
                }
            }

            // 检查是否有其他任务（logs或body）在运行
            if (!await _sharedSemaphore.WaitAsync(0))
            {
                _logger.Warning($"{logInfoTag} 已有任务正在执行，请稍后再试");
                //return BadRequest(BodyEncryptResponse.ErrorResult("已有任务正在执行，请稍后再试"));
                return ApiResponse.Fail("已有任务正在执行，请稍后再试").ToActionResult();
            }

            // 验证模型
            if (!ModelState.IsValid)
            {
                _logger.Warning($"{logInfoTag} 验证模型：{ModelState}");
                _sharedSemaphore.Release();
                return ApiResponse.Fail("模型验证失败").ToActionResult();
            }

            // 检查文件状态
            var (isValid, errorResult) = await CheckFilesStatusAsync(request, logInfoTag);
            if (!isValid)
            {
                _sharedSemaphore.Release();
                return ApiResponse.Fail("文件检查失败").ToActionResult();
            }



            // 启动后台任务
            try
            {
                // 创建取消令牌源
                var cts = new CancellationTokenSource();

                lock (_bodyLock)
                {
                    // 取消之前的任务（如果有）
                    _bodyCts?.Cancel();
                    _bodyCts?.Dispose();

                    _bodyCts = cts;
                    // 启动任务并保存引用
                    _bodyTask = RunBackgroundTaskAsync(request, operationId, logInfoTag, cts);
                }

                _logger.Information($"{logInfoTag} Body加密任务已启动");

                return ApiResponse.Ok("任务已启动").ToActionResult();
                // 立即返回成功
                //return Ok(new
                //{
                //    Message = "任务已启动",
                //    OperationId = operationId
                //});
            }
            catch (Exception ex)
            {
                // 如果启动过程中出错，必须释放信号量
                _sharedSemaphore.Release();
                _logger.Error($"{logInfoTag} 启动任务失败: {ex.Message}");
                return ApiResponse.Fail($"启动失败: {ex.Message}").ToActionResult();
            }
        }
        [HttpGet("body/encryption/stop")]
        public async Task<IActionResult> Stop()
        {
            Tools.OutputRequestInfo(Request);
            string operationId = Tools.GetOperationId();
            string currentRequestPath = Request.Path;
            string logInfoTag = $"[{operationId}] [{currentRequestPath}]";
            _logger.Information($"{logInfoTag} 停止任务...");
            Task? taskToWait = null;
            CancellationTokenSource? ctsToStop = null;

            lock (_bodyLock)
            {
                if (_bodyCts == null)
                {
                    _logger.Information($"{logInfoTag} 没有正在运行的任务");
                    return ApiResponse.Fail("没有正在运行的任务").ToActionResult();
                }

                ctsToStop = _bodyCts;
                taskToWait = _bodyTask;
            }

            try
            {
                // 发送取消信号
                ctsToStop.Cancel();
                _logger.Information($"{logInfoTag} 取消信号已发送");
                // 等待任务完成
                if (taskToWait != null)
                {
                    try
                    {
                        // 等待任务完成或被取消
                        var completedTask = await Task.WhenAny(
                            taskToWait,
                            Task.Delay(_cancellationTimeout)
                        );

                        if (completedTask == taskToWait)
                        {
                            // 任务已完成（正常完成或被取消）
                            _logger.Information($"{logInfoTag} 任务已成功停止");
                            lock (_bodyLock)
                            {
                                if (_bodyCts == ctsToStop)
                                {
                                    SafeReleaseSharedSemaphore(logInfoTag);
                                    _bodyCts?.Dispose();
                                    _bodyCts = null;
                                    _bodyTask = null;
                                }
                            }
                            _logger.Warning($"{logInfoTag} 任务已停止");
                            await TaskProgress.CancelAsync(step : "[手动停止]");
                            return ApiResponse.Ok("任务已停止").ToActionResult();
                        }
                        else
                        {
                            // 超时
                            lock (_bodyLock)
                            {
                                if (_bodyCts == ctsToStop)
                                {
                                    SafeReleaseSharedSemaphore(logInfoTag);
                                    _bodyCts?.Dispose();
                                    _bodyCts = null;
                                    _bodyTask = null;
                                }
                            }
                            _logger.Warning($"{logInfoTag} 任务已停止（任务停止超时，已自动资源已清理）");
                            await TaskProgress.CancelAsync(step : "[手动停止]");
                            return ApiResponse.Ok("任务已停止").ToActionResult();
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.Error(ex, $"{logInfoTag} 等待任务停止时发生异常");
                        throw;
                    }
                }
                else
                {
                    // 没有任务实例，只需清理资源
                    lock (_bodyLock)
                    {
                        _logger.Information($"{logInfoTag} 无任务实例，仅清理资源");
                        SafeReleaseSharedSemaphore(operationId);
                        _bodyCts?.Dispose();
                        _bodyCts = null;
                    }

                    _logger.Warning($"{logInfoTag} 任务已停止，无任务实例，仅清理资源");
                    await TaskProgress.CancelAsync(step : "[手动停止]");
                    return ApiResponse.Ok("任务已停止").ToActionResult();
                }
            }
            catch (Exception ex)
            {
                _logger.Error($"{logInfoTag} 停止任务失败：{ex.Message}");
                return ApiResponse.Fail("停止任务失败").ToActionResult();
            }
        }

        [HttpGet("body/encryption/status")]
        public async Task<IActionResult> GetStatusAsync()
        {
            Tools.OutputRequestInfo(Request);
            string operationId = Tools.GetOperationId();
            var currentRequestPath = Request.Path;
            _logger.Information($"[{operationId}] [{currentRequestPath}] 获取任务状态");
            var status = await TaskProgress.Status();
            return Ok(status);
        }


        private static async Task RunBackgroundTaskAsync(BodyEncryptRequest request, string operationId, string logInfoTag, CancellationTokenSource cts)
        {
            try
            {
                await TaskProgress.StartAsync(request.CaseName);
                _logger.Information($"{logInfoTag} =====任务开始=====");
                /*Main Function*/
                await EncryptionWorkflow.RunAsync(request, operationId, cts.Token);
                _logger.Information($"{logInfoTag} =====任务结束=====");
            }
            catch (OperationCanceledException)
            {
                _logger.Warning($"{logInfoTag} 任务被取消");
                await TaskProgress.FailAsync("[长任务]", "任务被取消");
            }
            catch (Exception ex)
            {
                _logger.Warning($"{logInfoTag} 长任务执行失败: {ex.Message}");
                await TaskProgress.FailAsync("[长任务]", $"执行失败: {ex.Message}");
            }
            finally
            {
                lock (_bodyLock)
                {
                    if (_bodyCts == cts)
                    {
                        _bodyCts = null;
                        _bodyTask = null;
                    }
                }
                cts.Dispose();
                SafeReleaseSharedSemaphore(logInfoTag);
            }
        }


        // 安全释放信号量，避免因异常导致信号量未释放而造成死锁
        private static void SafeReleaseSharedSemaphore(string logInfoTag)
        {
            try
            {
                // 尝试释放一次
                _sharedSemaphore.Release();
                _logger.Information($"{logInfoTag} 信号量释放成功");
            }
            catch (SemaphoreFullException)
            {
                // 信号量已满，忽略
                _logger.Warning($"{logInfoTag} 信号量已处于最大值");
            }
            catch (ObjectDisposedException)
            {
                _logger.Error($"{logInfoTag} 信号量已被释放");
            }
        }
        // 检查文件是否至少有两行内容（可以根据实际需求调整）
        private static bool HasAtLeastTwoLines(string filePath)
        {
            using var reader = new StreamReader(filePath);
            // 读取第一行
            if (reader.ReadLine() == null)
                return false;

            // 读取第二行
            return reader.ReadLine() != null;
        }

        // 检查相关文件状态的局部函数，返回是否有效和错误结果（如果无效）
        // 检查相关文件状态的局部函数，返回是否有效和错误结果（如果无效）
        private static async Task<(bool IsValid, IActionResult? ErrorResult)> CheckFilesStatusAsync(BodyEncryptRequest request, string logInfoTag)
        {
            string caseName = request.CaseName;
            string casePath = Tools.GetScenePath(caseName);
            string cacheFile = Tools.GetCacheFilePath(caseName);
            string interfaceFile = Tools.GetInterfaceFilePath(caseName);
            string parameterFile = Tools.GetParameterFilePath(caseName);

            // 局部函数 - 不要在这里释放信号量
            async Task<(bool, IActionResult?)> HandleError(string errorType, string details)
            {
                // 移除这行：SafeReleaseSharedSemaphore(logInfoTag);
                // 移除这行：_bodyCts = null;
                _logger.Error($"{logInfoTag} {errorType}：{details}");
                await TaskProgress.FailAsync("[启动任务]", $"{errorType}: {details}");
                return (false, ApiResponse.Fail($"{errorType}：{details}").ToActionResult());
            }

            // 检查目录
            if (!Directory.Exists(casePath))
                return await HandleError("场景目录不存在", casePath);

            // 通用文件检查函数
            async Task<(bool, IActionResult?)?> CheckFile(string filePath, string fileType, bool checkContent = true)
            {
                if (!System.IO.File.Exists(filePath))
                    return await HandleError($"{fileType}不存在", filePath);

                if (checkContent && !HasAtLeastTwoLines(filePath))
                    return await HandleError($"{fileType}缺少内容", filePath);

                return null; // 检查通过
            }

            // 检查接口文件
            var interfaceCheck = await CheckFile(interfaceFile, "接口文件");
            if (interfaceCheck.HasValue) return interfaceCheck.Value;

            // 检查参数化文件
            var parameterCheck = await CheckFile(parameterFile, "参数化文件");
            if (parameterCheck.HasValue) return parameterCheck.Value;

            // 解析接口文件
            var interfaceLines = FileService.ParseInterfaceFile(interfaceFile);

            // 检查接口文件格式
            foreach (var interfaceLine in interfaceLines)
            {
                int begIdx = interfaceLine.BeginParamIdx;
                int endIdx = interfaceLine.EndParamIdx;
                var apiPath = interfaceLine.Path;

                // 检查索引范围有效性
                if (begIdx <= 0 || endIdx <= 0 || endIdx < begIdx)
                    return await HandleError("接口文件范围格式异常", $"接口路径：{apiPath}，索引范围：{begIdx} ~ {endIdx}");

                // 检查请求体格式
                if (!JsonHelper.IsValidJson(interfaceLine.Body))
                    return await HandleError("接口文件请求体格式异常", $"接口路径：{apiPath}，请求体：{interfaceLine.Body}");
            }

            // 根据缓存模式检查
            if (request.UseCache)
            {
                // 检查缓存文件
                var cacheCheck = await CheckFile(cacheFile, "缓存文件");
                if (cacheCheck.HasValue) return cacheCheck.Value;

                var cacheLines = FileService.ReadCacheFile(cacheFile);
                int cacheLinesCount = cacheLines.Count;

                // 检查索引范围
                foreach (var interfaceLine in interfaceLines)
                {
                    if (interfaceLine.EndParamIdx > cacheLinesCount)
                    {
                        return await HandleError("接口文件索引范围异常", $"缓存文件行数: {cacheLinesCount}，接口索引范围：{interfaceLine.BeginParamIdx} ~ {interfaceLine.EndParamIdx}");
                    }
                }
            }
            else
            {
                var parameterLines = FileService.ParseParameterFile(parameterFile);
                int parameterLinesCount = parameterLines.Count;

                // 检查索引范围
                foreach (var interfaceLine in interfaceLines)
                {
                    if (interfaceLine.EndParamIdx > parameterLinesCount)
                    {
                        return await HandleError("接口文件索引范围异常", $"参数化文件行数: {parameterLinesCount}，接口索引范围：{interfaceLine.BeginParamIdx} ~ {interfaceLine.EndParamIdx}");
                    }
                }
            }
            return (true, null);
        }
    }
}