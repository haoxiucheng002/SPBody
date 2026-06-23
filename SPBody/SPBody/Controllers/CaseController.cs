using DocumentFormat.OpenXml.Office2016.Excel;
using Microsoft.AspNetCore.Mvc;
using Org.BouncyCastle.Asn1.Ocsp;
using Serilog;
using SPBody.Helpers;
using SPBody.Models;
using System.Text;
using ILogger = Serilog.ILogger;

namespace SPBody.Controllers
{
    [ApiController]
    [Route("api/case")]
    public class CaseController : ControllerBase
    {
        private static readonly ILogger _logger = Log.ForContext<EncryptionController>();


        [HttpGet("files/info")]
        public IActionResult GetFilesInfo([FromQuery] string caseName)
        {
            Tools.OutputRequestInfo(Request);
            try
            {
                // 验证必填参数
                if (string.IsNullOrWhiteSpace(caseName))
                {
                    return ApiResponse.Fail("caseName参数不能为空").ToActionResult();
                }

                string caseDirectoryPath = Tools.GetScenePath(caseName);

                // 验证路径是否存在
                if (!Directory.Exists(caseDirectoryPath))
                {
                    return ApiResponse.Fail($"目录不存在: {caseName}").ToActionResult();
                }

                // 配置扫描选项
                var options = new ScanOptions
                {
                    ParallelProcessing = false,
                    UseFileSystemCache = true
                };

                // 执行扫描并计时
                var stopwatch = System.Diagnostics.Stopwatch.StartNew();
                var dirSummary = DirectoryFileHelper.ScanSingleDirectoryOptimized(caseDirectoryPath, options);
                stopwatch.Stop();

                // 处理空结果
                if (dirSummary.Files == null || dirSummary.Files.Count == 0)
                {
                    return ApiResponse.Fail("目录中没有文件").ToActionResult();
                }

                // 对文件进行排序
                dirSummary.Files = DirectoryFileHelper.SortFiles(dirSummary.Files);

                var result = new
                {
                    scanInfo = new
                    {
                        scanDuration = $"{stopwatch.Elapsed.TotalSeconds:F3}秒"
                    },
                    directoryInfo = new
                    {
                        directoryPath = dirSummary.DirectoryPath,
                        directoryName = dirSummary.DirectoryName,
                        fileCount = dirSummary.FileCount,
                        totalSize = dirSummary.TotalSizeFormatted,
                        scanDuration = dirSummary.ScanDuration.TotalSeconds.ToString("F3") + "秒"
                    },
                    files = dirSummary.Files.Select(f => new
                    {
                        f.FileName,
                        f.SizeFormatted,
                        creationTime = f.CreationTime != DateTime.MinValue ? f.CreationTime.ToString("yyyy-MM-dd HH:mm:ss") : null,
                        lastWriteTime = f.LastWriteTime != DateTime.MinValue ? f.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss") : null,
                        f.FileType
                    })
                };

                return ApiResponse.Ok(data : result).ToActionResult();
            }
            catch (DirectoryNotFoundException ex)
            {
                return ApiResponse.Fail(message : $"目录未找到：{ex.Message}").ToActionResult();
            }
            catch (UnauthorizedAccessException ex)
            {
                return ApiResponse.Fail(message: $"无权限访问该目录,{ex.Message}").ToActionResult();
            }
            catch (Exception ex)
            {
                return ApiResponse.Fail(message: $"扫描过程中发生错误,{ex.Message}").ToActionResult();
            }
        }


        [HttpGet("name/list")]
        public IActionResult GetCaseList()
        {
            Tools.OutputRequestInfo(Request);

            string operationId = Tools.GetOperationId();
            var path = ConfigInfo.ParamsPath();
            var caseList = Tools.GetFolders(path);
            // 移除不需要的文件夹
            caseList.Remove("historyLogReplay");

            _logger.Information($"[{operationId}]  获取用例名称列表");
            try
            {
                if(caseList == null || caseList.Count == 0)
                {
                    _logger.Warning($"[{operationId}] 用例名称列表为空");
                    return ApiResponse.Fail("获取失败，列表为空").ToActionResult();
                }
                else
                {
                    _logger.Information($"[{operationId}] 用例名称列表获取成功，列表：{string.Join(", ", caseList)}");
                    return ApiResponse.Ok(caseList, "获取成功").ToActionResult();
                }
            }
            catch (Exception ex)
            {
                _logger.Error(ex, $"[{operationId}] 获取用例名称列表失败");
                return ApiResponse.Fail("获取失败").ToActionResult();
            }
        }
    }
}
