using System.Collections.Concurrent;

namespace SPBody.Helpers
{
    public class FileDetailInfo
    {
        public required string FileName { get; set; }
        public required string DirectoryPath { get; set; }
        public required string DirectoryName { get; set; }
        public long SizeInBytes { get; set; }
        public required string SizeFormatted { get; set; }
        public DateTime CreationTime { get; set; }
        public DateTime LastWriteTime { get; set; }
        public required string FileType { get; set; }
        public TimeSpan? ReadTime { get; set; } // 可选：文件读取时间
    }

    public class DirectorySummaryInfo
    {
        public string? DirectoryPath { get; set; }
        public string? DirectoryName { get; set; }
        public int FileCount { get; set; }
        public long TotalSizeInBytes { get; set; }
        public string? TotalSizeFormatted { get; set; }
        public List<FileDetailInfo> Files { get; set; } = [];
        public TimeSpan ScanDuration { get; set; } // 扫描耗时
    }

    public class RootDirectoryInfoResult
    {
        public string? RootPath { get; set; }
        public string? RootName { get; set; }
        public List<DirectorySummaryInfo> SubDirectories { get; set; } = [];
        public int TotalSubDirectories { get; set; }
        public int TotalFiles { get; set; }
        public long GrandTotalSizeInBytes { get; set; }
        public string? GrandTotalSizeFormatted { get; set; }
        public TimeSpan TotalScanDuration { get; set; }
        public Dictionary<string, object> ScanStatistics { get; set; } = [];
    }

    public class ScanOptions
    {
        public bool ParallelProcessing { get; set; } = true;       // 是否并行处理
        public int MaxDegreeOfParallelism { get; set; } = Environment.ProcessorCount; // 并行度
        public bool IncludeReadTime { get; set; } = false;         // 是否包含读取时间
        public int BufferSize { get; set; } = 81920;               // 缓冲区大小（80KB）
        public bool UseFileSystemCache { get; set; } = true;       // 是否使用文件系统缓存
    }

    public static class DirectoryFileHelper
    {
        private static readonly HashSet<string> ExactMatchFiles = new(StringComparer.OrdinalIgnoreCase)
        {
            "cache.txt",
            "interface.ini",
            "parameter.txt"
        };

        private static readonly ConcurrentDictionary<string, FileDetailInfo> FileCache = new();

        public static List<object> ScanSingleDirectorySimple(string caseDirectoryPath)
        {
            List<string> fileNames = ["interface.ini", "parameter.txt", "cache.txt"];
            var files = new List<object>();

            foreach (var fileName in fileNames)
            {
                string fullPath = Path.Combine(caseDirectoryPath, fileName);

                if (System.IO.File.Exists(fullPath))
                {
                    var fileInfo = new FileInfo(fullPath);
                    files.Add(new
                    {
                        name = fileName,
                        //size = fileInfo.Length,
                        sizeFormatted = FormatFileSize(fileInfo.Length),
                        lastModified = fileInfo.LastWriteTime
                    });
                }
            }
            return files;
        }


        /// <summary>
        /// 获取根目录下所有子文件夹中的文件详细信息（优化版）
        /// </summary>
        public static RootDirectoryInfoResult GetFilesFromRootDirectory(string rootPath, ScanOptions? options = null)
        {
            options ??= new ScanOptions();
            var startTime = DateTime.Now;

            if (!Directory.Exists(rootPath))
            {
                throw new DirectoryNotFoundException($"根目录不存在: {rootPath}");
            }

            var result = new RootDirectoryInfoResult
            {
                RootPath = rootPath,
                RootName = new DirectoryInfo(rootPath).Name,
                SubDirectories = [],
                ScanStatistics = []
            };

            try
            {
                // 获取根目录下的所有子文件夹
                var subDirectories = Directory.GetDirectories(rootPath, "*", SearchOption.TopDirectoryOnly);
                result.ScanStatistics["SubDirectoriesFound"] = subDirectories.Length;

                // 使用并行处理子目录
                if (options.ParallelProcessing && subDirectories.Length > 1)
                {
                    var concurrentResults = new ConcurrentBag<DirectorySummaryInfo>();

                    Parallel.ForEach(subDirectories,
                        new ParallelOptions { MaxDegreeOfParallelism = options.MaxDegreeOfParallelism },
                        subDir =>
                        {
                            var dirSummary = ScanSingleDirectoryOptimized(subDir, options);
                            if (dirSummary.Files.Count != 0)
                            {
                                dirSummary.Files = SortFiles(dirSummary.Files);
                                concurrentResults.Add(dirSummary);
                            }
                        });

                    result.SubDirectories = [.. concurrentResults.OrderBy(d => d.DirectoryName)];
                }
                else
                {
                    foreach (var subDir in subDirectories)
                    {
                        var dirSummary = ScanSingleDirectoryOptimized(subDir, options);
                        if (dirSummary.Files.Count != 0)
                        {
                            dirSummary.Files = SortFiles(dirSummary.Files);
                            result.SubDirectories.Add(dirSummary);
                        }
                    }
                }

                // 计算总计
                result.TotalSubDirectories = result.SubDirectories.Count;
                result.TotalFiles = result.SubDirectories.Sum(d => d.FileCount);
                result.GrandTotalSizeInBytes = result.SubDirectories.Sum(d => d.TotalSizeInBytes);
                result.GrandTotalSizeFormatted = FormatFileSize(result.GrandTotalSizeInBytes);
                result.TotalScanDuration = DateTime.Now - startTime;

                // 添加统计信息
                result.ScanStatistics["TotalFilesScanned"] = result.TotalFiles;
                result.ScanStatistics["TotalSizeGB"] = Math.Round(result.GrandTotalSizeInBytes / (1024.0 * 1024.0 * 1024.0), 2);
                result.ScanStatistics["ScanDurationSeconds"] = Math.Round(result.TotalScanDuration.TotalSeconds, 2);
                result.ScanStatistics["CacheHitRate"] = CalculateCacheHitRate();
            }
            catch (Exception ex)
            {
                result.ScanStatistics["Fail"] = ex.Message;
                throw;
            }

            return result;
        }

        /// <summary>
        /// 优化的单个目录扫描
        /// </summary>
        public static DirectorySummaryInfo ScanSingleDirectoryOptimized(string directoryPath, ScanOptions options)
        {
            var dirStartTime = DateTime.Now;
            var dirSummary = new DirectorySummaryInfo
            {
                DirectoryPath = directoryPath,
                DirectoryName = new DirectoryInfo(directoryPath).Name,
                Files = []
            };

            try
            {
                // 使用枚举器提高大目录性能
                var matchingFiles = FindMatchingFilesFast(directoryPath);

                foreach (var filePath in matchingFiles)
                {
                    try
                    {
                        FileDetailInfo detail;

                        // 检查缓存
                        if (options.UseFileSystemCache && FileCache.TryGetValue(filePath, out var cachedDetail))
                        {
                            detail = cachedDetail;
                        }
                        else
                        {
                            detail = CreateFileDetailInfo(filePath, directoryPath, dirSummary.DirectoryName, options);

                            if (options.UseFileSystemCache)
                            {
                                FileCache.TryAdd(filePath, detail);
                            }
                        }

                        dirSummary.Files.Add(detail);
                        dirSummary.TotalSizeInBytes += detail.SizeInBytes;  // ✅ 累加大小
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"警告：无法读取文件信息 {filePath} - {ex.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"警告：无法访问目录 {directoryPath} - {ex.Message}");
            }

            dirSummary.FileCount = dirSummary.Files.Count;
            dirSummary.TotalSizeFormatted = FormatFileSize(dirSummary.TotalSizeInBytes);
            dirSummary.ScanDuration = DateTime.Now - dirStartTime;

            return dirSummary;
        }

        /// <summary>
        /// 快速查找匹配的文件（使用枚举器避免创建大数组）
        /// </summary>
        private static IEnumerable<string> FindMatchingFilesFast(string directoryPath)
        {
            var exactMatches = new List<string>();
            var datFiles = new List<string>();

            try
            {
                // 使用枚举器逐个处理文件，避免一次性加载所有文件到内存
                foreach (var filePath in Directory.EnumerateFiles(directoryPath, "*.*", SearchOption.TopDirectoryOnly))
                {
                    var fileName = Path.GetFileName(filePath);

                    // 精确匹配文件
                    if (ExactMatchFiles.Contains(fileName))
                    {
                        exactMatches.Add(filePath);
                    }
                    // 匹配 dat 文件
                    else if (fileName.StartsWith("api_trade", StringComparison.OrdinalIgnoreCase) &&
                             fileName.EndsWith(".dat", StringComparison.OrdinalIgnoreCase))
                    {
                        datFiles.Add(filePath);
                    }
                }
            }
            catch (UnauthorizedAccessException)
            {
                // 忽略无权限访问的目录
                yield break;
            }

            // 先返回精确匹配的文件
            foreach (var file in exactMatches.OrderBy(f => f))
            {
                yield return file;
            }

            // 再返回 dat 文件，按创建时间排序
            foreach (var file in datFiles
                .OrderBy(f => File.GetCreationTime(f))
                .ThenBy(f => f))
            {
                yield return file;
            }
        }

        /// <summary>
        /// 创建文件详细信息（优化版）
        /// </summary>
        private static FileDetailInfo CreateFileDetailInfo(string filePath, string directoryPath, string directoryName, ScanOptions options)
        {
            var fileInfo = new FileInfo(filePath);
            _ = options.IncludeReadTime ? DateTime.Now : (DateTime?)null;

            var detail = new FileDetailInfo
            {
                FileName = fileInfo.Name,
                DirectoryPath = directoryPath,
                DirectoryName = directoryName,
                SizeInBytes = fileInfo.Length,
                SizeFormatted = FormatFileSize(fileInfo.Length),
                CreationTime = fileInfo.CreationTime,
                LastWriteTime = fileInfo.LastWriteTime,
                FileType = GetFileType(fileInfo.Name),
            };
            return detail;
        }

        /// <summary>
        /// 清除缓存
        /// </summary>
        public static void ClearCache()
        {
            FileCache.Clear();
        }

        /// <summary>
        /// 计算缓存命中率
        /// </summary>
        private static double CalculateCacheHitRate()
        {
            // 这里可以添加缓存统计逻辑
            return 0; // 简化版本
        }

        /// <summary>
        /// 对文件进行排序
        /// </summary>
        public static List<FileDetailInfo> SortFiles(List<FileDetailInfo> files)
        {
            // 定义固定顺序的文件名
            var fixedOrder = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                { "interface.ini", 1 },
                { "parameter.txt", 2 },
                { "cache.txt", 3 }
            };

            return [.. files
                .OrderBy(f =>
                {
                    if (fixedOrder.TryGetValue(f.FileName, out int order))
                        return order;
                    if (f.FileName.StartsWith("api_trade", StringComparison.OrdinalIgnoreCase))
                        return 4;
                    return 5;
                })
                .ThenBy(f =>
                {
                    if (f.FileName.StartsWith("api_trade", StringComparison.OrdinalIgnoreCase))
                        return f.CreationTime;
                    return DateTime.MinValue;
                })];
        }

        /// <summary>
        /// 格式化文件大小
        /// </summary>
        private static string FormatFileSize(long bytes)
        {
            string[] sizes = ["B", "KB", "MB", "GB", "TB"];
            double len = bytes;
            int order = 0;

            while (len >= 1024 && order < sizes.Length - 1)
            {
                order++;
                len /= 1024;
            }

            return $"{len:0.##} {sizes[order]}";
        }

        /// <summary>
        /// 获取文件类型
        /// </summary>
        private static string GetFileType(string fileName)
        {
            var extension = Path.GetExtension(fileName).ToLowerInvariant();

            return extension switch
            {
                ".txt" => "文本文件",
                ".ini" => "配置文件",
                ".dat" => "数据文件",
                _ => "其他文件"
            };
        }
    }
}