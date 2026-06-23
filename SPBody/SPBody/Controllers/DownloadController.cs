using DocumentFormat.OpenXml.Office2016.Excel;
using Microsoft.AspNetCore.Mvc;
using Org.BouncyCastle.Asn1.Ocsp;
using Serilog;
using SPBody.Helpers;
using SPBody.Models;
using SPBody.Services;
using ILogger = Serilog.ILogger;

namespace SPBody.Controllers
{
    [ApiController]
    [Route("api")]  
    public class DownloadController : ControllerBase
    {
        private readonly IFileDownloadService _fileDownloadService;
        private readonly ILogger _logger = Log.ForContext<DownloadController>();

        public DownloadController(IFileDownloadService fileDownloadService)
        {
            _fileDownloadService = fileDownloadService;
        }

        [HttpGet("file/parameter/download")]
        public async Task<IActionResult> DownloadFileAsync([FromQuery] string caseName, [FromQuery] string fileName)
        {
            Tools.OutputRequestInfo(Request);
            _logger.Information("请求 URL: {url}", $"{Request.Path}&caseName={caseName}&fileName={fileName}");
            try
            {
                string datFilePath = Tools.GetDatFilePath(caseName);
                Response.Headers.Append("Accept-Ranges", "bytes");
                return await _fileDownloadService.DownloadFileAsync(datFilePath, fileName);
                //return ApiResponse.Ok(data: result, message: "文件下载成功").ToActionResult();
            }
            catch (Exception ex)
            {
                var errMsg = $"文件名: {fileName}, 下载文件错误：{ex.Message}";
                _logger.Error(errMsg);
                return ApiResponse.Fail(message: errMsg).ToActionResult();
            }
        }

        [HttpGet("history/replay/download")]
        public async Task<IActionResult> DownloadLogFileAsync([FromQuery] string fileName)
        {
            Tools.OutputRequestInfo(Request);
            try
            {
                var datFilePath = HistoryLogService.HisDatPath;
                Response.Headers.Append("Accept-Ranges", "bytes");
                return await _fileDownloadService.DownloadFileAsync(datFilePath, fileName);
            }
            catch (Exception ex)
            {
                var errMsg = $"文件名: {fileName}, 下载文件错误：{ex.Message}";
                _logger.Error(errMsg);
                return ApiResponse.Fail(message: errMsg).ToActionResult();
            }
        }
    }
}
