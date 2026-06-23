using DocumentFormat.OpenXml.Bibliography;
using DocumentFormat.OpenXml.Office2016.Excel;
using Microsoft.AspNetCore.Mvc;
using Org.BouncyCastle.Asn1.Ocsp;
using Serilog;
using SPBody.Helpers;
using SPBody.Models;
using SPBody.Services;
using System.Collections.Concurrent;
using System.Text.Json;
using static SPBody.Helpers.JsonHelper;
using ILogger = Serilog.ILogger;

namespace SPBody.Controllers
{
    [ApiController]
    [Route("api/report")]  // 路由
    public class ReportController(ReportService reportService, IFileDownloadService fileDownloadService, TestServerAPI testServerAPI) : ControllerBase
    {
        private readonly ReportService _reportService = reportService;
        private readonly IFileDownloadService _fileDownloadService = fileDownloadService;
        private readonly TestServerAPI _testServerAPI = testServerAPI;
        private static readonly ILogger _logger = Log.ForContext<ReportController>();




        [HttpPost("export/generate")]
        public async Task<IActionResult> Gen([FromBody] ReportRequest request)
        {
            Tools.OutputRequestInfo(Request, request);

            // 检查是否有正在生成的任务
            if (!ReportTaskStorage.TryStartGeneration())
            {
                return ApiResponse.Fail("已有报告正在生成中，请稍后再试").ToActionResult();
            }
            var cts = new CancellationTokenSource();
            try
            {

                if (!ConfigInfo.TestMockEnabled())
                {
                    //测试平台检查
                    var _testServerIp = ConfigInfo.TestServerIp();
                    var _testServerPort = ConfigInfo.TestServerPort();
                    var ipPortPass = await Tools.IsPortOpenAsync($"{_testServerIp}:{_testServerPort}");
                    if (!ipPortPass)
                        return ApiResponse.Fail($"测试平台访问失败：{_testServerIp}:{_testServerPort}").ToActionResult();


                    //taskid检查
                    List<string> taskidList = [.. request.TaskInfo.Select(t => t.TaskId)];
                    var errMsgList = await _reportService.CheckTaskidStatus(taskidList);
                    if (errMsgList != null && errMsgList.Count > 0)
                    {
                        _logger.Error($"任务ID存在异常，请检查！");
                        return ApiResponse.Fail(errMsgList, "任务ID存在异常，请检查！").ToActionResult();
                    }
                }


                var reportId = Tools.GetOperationId();
                var reportTask = new ReportTask
                {
                    ReportId = reportId,
                    Status = "pending",
                    CreatedAt = DateTime.Now,
                    CancellationTokenSource = cts  

                };
                ReportTaskStorage.Add(reportId, reportTask);

                /*Main Function*/
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await _reportService.MainAsync(reportId, request.PlanId, request.TaskInfo, cts.Token);
                    }
                    finally
                    {
                        // 生成完成（成功/失败/取消）后释放锁
                        ReportTaskStorage.EndGeneration();
                    }
                });
                return ApiResponse.Ok(data:new { reportId, status = "pending", message = "任务已提交" }).ToActionResult();
            }
            catch (Exception ex)
            {
                // 发生异常时也要释放锁
                ReportTaskStorage.EndGeneration();
                return ApiResponse.Fail(ex.Message).ToActionResult();
            }
        }
        // 2. 查询任务状态
        [HttpGet("export/status")]
        public IActionResult GetStatus([FromQuery] string reportId)
        {
            Tools.OutputRequestInfo(Request);
            var reportTask = ReportTaskStorage.Get(reportId);
            if (reportTask == null)
                return ApiResponse.Fail("任务不存在").ToActionResult();

            return ApiResponse.Ok(message:"查询成功",data: new
            {
                reportId = reportTask.ReportId,
                status = reportTask.Status,
                downloadUrl = reportTask.DownloadUrl,
                errorMessage = reportTask.ErrorMessage,
                createdAt = reportTask.CreatedAt,
                completedAt = reportTask.CompletedAt
            }).ToActionResult();    

        }
        // 3. 下载报告
        [HttpGet("export/download")]
        public async Task<IActionResult> DownloadAsync([FromQuery] string reportId)
        {
            Tools.OutputRequestInfo(Request);
            var reportTask = ReportTaskStorage.Get(reportId);
            if (reportTask == null)
                return ApiResponse.Fail("任务不存在").ToActionResult();

            if (reportTask.Status != "completed")
                return ApiResponse.Fail(message: "报告尚未生成完成", data: new { status = reportTask.Status }).ToActionResult();

            if (string.IsNullOrEmpty(reportTask.DownloadUrl))
                return ApiResponse.Fail(message: "文件不存在").ToActionResult();

            // 返回文件

            var fullPath = reportTask.DownloadUrl;
            if (string.IsNullOrEmpty(fullPath))
            {
                return ApiResponse.Fail(message: "未找到文件下载路径").ToActionResult();
            }
            else
            {
                var reportName = Path.GetFileName(fullPath);
                var reportPath = Path.GetDirectoryName(fullPath);
                return await _fileDownloadService.DownloadFileAsync(reportPath!, reportName);
            }
            //var fileBytes = System.IO.File.ReadAllBytes(reportTask.DownloadUrl);
            //return File(fileBytes, "application/vnd.openxmlformats-officedocument.wordprocessingml.document", $"{reportName}");
        }

        [HttpGet("export/stop")]
        public async Task<IActionResult> StopAsync([FromQuery] string reportId)
        {
            Tools.OutputRequestInfo(Request);
            var reportTask = ReportTaskStorage.Get(reportId);
            if (reportTask == null)
                return ApiResponse.Fail("任务不存在").ToActionResult();

            if (reportTask.Status != "processing")
                return ApiResponse.Fail("任务未在处理中，无法停止").ToActionResult();

            reportTask.CancellationTokenSource?.Cancel();  // ← 使用保存的 CTS
                                                           // 更新任务状态
            reportTask.Status = "failed";
            reportTask.ErrorMessage = "用户主动停止";
            ReportTaskStorage.Update(reportId, reportTask);

            // 注意：锁会在后台任务的 finally 中释放，这里不需要重复释放
            return ApiResponse.Ok(message: "已请求停止生成").ToActionResult();
        }

    }

    // 任务状态存储（生产环境用 Redis 或数据库）
    public static class ReportTaskStorage
    {
        private static readonly ConcurrentDictionary<string, ReportTask> _reportTasks = new();
        private static readonly SemaphoreSlim _globalLock = new(1, 1);
        public static void Add(string reportId, ReportTask reportTask) => _reportTasks[reportId] = reportTask;
        public static ReportTask? Get(string reportId) => _reportTasks.GetValueOrDefault(reportId);
        public static void Update(string reportId, ReportTask reportTask) => _reportTasks[reportId] = reportTask;

        // 添加：尝试获取生成权限
        public static bool TryStartGeneration()
        {
            return _globalLock.Wait(0); // 0秒等待，立即返回
        }

        // 添加：释放生成权限
        public static void EndGeneration()
        {
            try
            {
                _globalLock.Release();
            }
            catch (SemaphoreFullException)
            {
                // 锁已经被释放，忽略
            }
        }
    }

    public class ReportTask
    {
        public string ReportId { get; set; } = string.Empty;
        public string Status { get; set; } = "pending"; // pending, processing, completed, failed
        public string? DownloadUrl { get; set; }
        public string? ErrorMessage { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? CompletedAt { get; set; }
        public CancellationTokenSource? CancellationTokenSource { get; set; }

    }

}
