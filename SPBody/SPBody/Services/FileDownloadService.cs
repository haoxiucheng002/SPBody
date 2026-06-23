using Microsoft.AspNetCore.Mvc;
using Serilog;
using System.IO.Compression;
using ILogger = Serilog.ILogger;

namespace SPBody.Services
{
    public interface IFileDownloadService
    {
        Task<IActionResult> DownloadFileAsync(
            string filePath,
            string fileName,
            bool enableRangeSupport = true);

        Task<IActionResult> DownloadFileFromStreamAsync(
            Stream fileStream,
            string fileName,
            long fileSize = -1,
            bool enableRangeSupport = true);

        Task<IActionResult> DownloadFileFromBytesAsync(
            byte[] fileBytes,
            string fileName,
            bool enableRangeSupport = true);
    }
    public class FileDownloadService : IFileDownloadService
    {
        private static readonly ILogger _logger = Log.ForContext<FileDownloadService>();
        /// <summary>
        /// 从文件路径下载
        /// </summary>
        public async Task<IActionResult> DownloadFileAsync(string filePath,string fileName,bool enableRangeSupport = true)
        {
            // 安全检查：路径遍历防护
            if (fileName.Contains("..") || fileName.Contains('/') || fileName.Contains('\\'))
            {
                var errMsg = $"非法的文件名: {fileName}";
                _logger.Error(errMsg);
                throw new ArgumentException(errMsg);
            }

            if (filePath.Contains(".."))
            {
                var errMsg = $"非法的文件路径: {filePath}";
                _logger.Error(errMsg);
                throw new ArgumentException(errMsg);
            }

            var fullPath = Path.Combine(filePath, fileName);
            if (!System.IO.File.Exists(fullPath))
            {
                var errMsg = $"文件不存在: {fullPath}";
                _logger.Error(errMsg);
                throw new ArgumentException(errMsg);
            }

            var fileInfo = new FileInfo(fullPath);
            _logger.Information($"开始下载文件: {fileName}, 路径: {filePath}, 大小: {FormatFileSize(fileInfo.Length)}");

            var stream = new FileStream(
                fullPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                81920,
                FileOptions.Asynchronous | FileOptions.SequentialScan
            );
            try
            {
                return CreateFileResult(stream, fileName, fileInfo.Length, enableRangeSupport);
            }
            catch (Exception ex)
            {
                _logger.Error($"下载文件失败: {fileName}, 路径: {filePath}, 错误: {ex.Message}");
                await stream.DisposeAsync();
                throw;
            }
        }

        /// <summary>
        /// 从流下载（适用于动态生成的文件）
        /// </summary>
        public async Task<IActionResult> DownloadFileFromStreamAsync(
            Stream fileStream,
            string fileName,
            long fileSize = -1,
            bool enableRangeSupport = true)
        {
            if (fileStream == null || !fileStream.CanRead)
            {
                _logger.Error($"无效的文件流: {fileName}");
                return new BadRequestObjectResult("无效的文件流");
            }

            _logger.Information($"开始下载文件流: {fileName}, 流类型: {fileStream.GetType().Name}");
            return CreateFileResult(fileStream, fileName, fileSize, enableRangeSupport);
        }

        /// <summary>
        /// 从字节数组下载（适用于小文件）
        /// </summary>
        public async Task<IActionResult> DownloadFileFromBytesAsync(
            byte[] fileBytes,
            string fileName,
            bool enableRangeSupport = true)
        {
            if (fileBytes == null || fileBytes.Length == 0)
            {
                _logger.Error($"文件内容为空: {fileName}");
                return new BadRequestObjectResult("文件内容为空");
            }

            _logger.Information($"开始下载文件: {fileName}, 大小: {FormatFileSize(fileBytes.Length)}");
            var stream = new MemoryStream(fileBytes);
            try
            {
                return CreateFileResult(stream, fileName, fileBytes.Length, enableRangeSupport);
            }
            catch
            {
                await stream.DisposeAsync();
                throw;
            }

        }

        /// <summary>
        /// 下载多个文件（打包成ZIP）
        /// </summary>
        public async Task<IActionResult> DownloadMultipleFilesAsync(
            List<DownloadFileItem> files,
            string zipFileName = "download.zip",
            bool enableRangeSupport = false)
        {
            if (files == null || files.Count == 0)
            {
                _logger.Error("文件列表为空");
                return new BadRequestObjectResult("文件列表为空");
            }

            // 验证所有文件是否存在
            foreach (var file in files)
            {
                if (!System.IO.File.Exists(file.FullPath))
                {
                    _logger.Error($"文件不存在: {file.FullPath}");
                    return new BadRequestObjectResult($"文件不存在: {file.FileName}");
                }
            }

            _logger.Information($"开始打包下载 {files.Count} 个文件，压缩包名称: {zipFileName}");

            var memoryStream = new MemoryStream();

            try  // 添加 try-catch 确保资源释放
            {
                using (var archive = new ZipArchive(memoryStream, ZipArchiveMode.Create, true))
                {
                    foreach (var file in files)
                    {
                        var entry = archive.CreateEntry(file.FileName, CompressionLevel.Optimal);
                        using (var entryStream = entry.Open())
                        using (var fileStream = new FileStream(file.FullPath, FileMode.Open, FileAccess.Read))
                        {
                            await fileStream.CopyToAsync(entryStream);
                        }
                        _logger.Information($"已添加文件: {file.FileName}");
                    }
                }

                memoryStream.Position = 0;

                if (!zipFileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    zipFileName += ".zip";
                }

                return CreateFileResult(memoryStream, zipFileName, memoryStream.Length, enableRangeSupport);
            }
            catch
            {
                await memoryStream.DisposeAsync();
                throw;
            }
        }

        /// <summary>
        /// 创建文件响应结果
        /// </summary>
        private static IActionResult CreateFileResult(
            Stream stream,
            string fileName,
            long fileSize,
            bool enableRangeSupport)
        {
            // 确保文件名称合法
            fileName = Path.GetFileName(fileName);

            // 设置断点续传支持
            if (enableRangeSupport && fileSize > 0)
            {
                // 注意：这里无法直接设置响应头，需要在 Controller 中设置
                // 因此推荐在 Controller 中调用 Service 前设置，或者使用自定义 FileResult
            }

            var contentType = GetContentType(fileName);
            return new FileStreamResult(stream, contentType)
            {
                FileDownloadName = fileName
            };
        }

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

        private static string GetContentType(string fileName)
        {
            string extension = Path.GetExtension(fileName).ToLowerInvariant();
            return extension switch
            {
                ".txt" => "text/plain",
                ".pdf" => "application/pdf",
                ".doc" => "application/msword",
                ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                ".xls" => "application/vnd.ms-excel",
                ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                ".jpg" or ".jpeg" => "image/jpeg",
                ".png" => "image/png",
                ".zip" => "application/zip",
                ".dat" => "application/octet-stream",
                _ => "application/octet-stream",
            };
        }
    }
    // 辅助类
    public class DownloadFileItem
    {
        public string FileName { get; set; } = string.Empty;
        public string FullPath { get; set; } = string.Empty;
    }
}
