using DocumentFormat.OpenXml.Wordprocessing;
using Google.Protobuf;
using Newtonsoft.Json.Linq;
using Org.BouncyCastle.Asn1.Ocsp;
using Serilog;
using Serilog.Core;
using SixLabors.Fonts;
using SPBody.Controllers;
using SPBody.Models;
using SPBody.Services;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using ILogger = Serilog.ILogger;

namespace SPBody.Helpers
{
    public class Tools
    {
        private static readonly ILogger _logger = Log.ForContext<EncryptionController>();

        //获取路径转文件名
        public static string UrlToFilename(string urlPath)
        {
            return urlPath.Trim('/').Replace('/', '_') + ".dat";
        }
        //获取状态文件
        public static string GetStatusFilePath()
        {
            return Path.Combine(GetParamsPath(), ".status");
        }
        //获取缓存文件
        public static string GetCacheFilePath(string caseName)
        {
            return Path.Combine(GetParamsPath(), caseName, "cache.txt");
        }
        //获取接口文件
        public static string GetInterfaceFilePath(string caseName)
        {
            return Path.Combine(GetParamsPath(), caseName, "interface.ini");
        }
        //获取参数文件
        public static string GetParameterFilePath(string caseName)
        {
            return Path.Combine(GetParamsPath(), caseName, "parameter.txt");
        }
        //获取Dat文件
        public static string GetDatFilePath(string caseName)
        {
            return Path.Combine(GetParamsPath(), caseName);
        }
        //获取用例路径
        public static string GetScenePath(string caseName)
        {
            return Path.Combine(GetParamsPath(), caseName);
        }
        //获取总用例参数路径
        public static string GetParamsPath()
        {
            return Path.Combine(GetRootPath(), "params");
        }
        //获取日志路径
        public static string GetLogsPath()
        {
            return Path.Combine(GetRootPath(), "logs");
        }
        //获取日志文件
        public static string GetLogsFilePath(IConfiguration configuration)
        {
            // 从配置文件获取文件名
            string fileName = configuration["LogPaths:FileName"] ?? "run.log";

            // 拼接完整路径
            string fullPath = Path.Combine(GetLogsPath(), fileName);

            // 确保目录存在
            string? directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }
            return fullPath;
        }
        //获取项目根路径
        private static string GetRootPath()
        {
            return AppDomain.CurrentDomain.BaseDirectory;
            //string windowsRootPath = AppDomain.CurrentDomain.BaseDirectory;
            //bool IsLinux = IsLinuxEnvironment();
            //string linuxRootPath = "/app";
            //string paramsFileRootPath = IsLinux ? linuxRootPath : windowsRootPath;
            //return paramsFileRootPath;
        }
        //获取操作ID
        public static string GetOperationId()
        {
            return Guid.NewGuid().ToString("N")[..8]; // 取前8位
        }
        public static bool IsLinuxEnvironment()
        {
            bool IsLinux = RuntimeInformation.IsOSPlatform(OSPlatform.Linux);
            return IsLinux;
        }
        public static async Task<List<string>> GetDatFilesAsync(string caseName)
        {
            string directoryPath = GetScenePath(caseName);
            var files = new List<string>();

            await Task.Run(() =>
            {
                try
                {
                    files = [.. Directory.GetFiles(directoryPath, "*.dat")];
                    Console.WriteLine($"找到 {files.Count} 个 .dat 文件");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"错误: {ex.Message}");
                }
            });

            return files;
        }
        public static string ToMillisecondsTimestamp(string timeString)
        {
            DateTime dateTime = DateTime.ParseExact(timeString, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            return new DateTimeOffset(dateTime).ToUnixTimeMilliseconds().ToString();
        }

        public static long GetBeijingTimestamp()
        {
            long timestamp = DateTimeOffset.Now.ToUnixTimeMilliseconds();
            return timestamp;
        }


        public static (JustificationValues TextLeft, JustificationValues TextCenter, JustificationValues TextRight) TextAlignment()
        {
            return (JustificationValues.Left, JustificationValues.Center, JustificationValues.Right);
        }
        public static (bool FontBoldYes, bool FontBoldNo) FontBold()
        {
            return (true, false);
        }
        public static (int TextIndent1, int TextIndent2, int TextIndent3) TextIndent()
        {
            int TextIndent1 = 1;
            int TextIndent2 = 2;
            int TextIndent3 = 3;
            return (TextIndent1, TextIndent2, TextIndent3);
        }
        public static float FontSizeDic(string fontSizeStr)
        {
            var fontSizeDic = new Dictionary<string, float>
            {
                {"初号",42},
                {"小初",36},
                {"一号",26},
                {"小一",24},
                {"二号",22},
                {"小二",18},
                {"三号",16},
                {"小三",15},
                {"四号",14},
                {"小四",12},
                {"五号",10.5f},
                {"小五",9},
                {"六号",7.5f},
                {"小六",6.5f},
                {"七号",5.5f},
                {"八号",5}
            };
            return fontSizeDic.TryGetValue(fontSizeStr, out float value) ? value : fontSizeDic["小四"];
        }
        public static string SpecialCharEncode(string str)
        {
            if(string.IsNullOrWhiteSpace(str))  return str;
            //用例/场景名包含特殊符号，导致无法保存为文件名，此方法将特殊符号编码，读取时再解码
            Dictionary<string, string> specialCharDic = new()
            {
                {"/","0x2F"},
                {"\\","0x5C"},
                {":","0x3A"},
                {"*","0x2A"},
                {"?","0x3F"},
                {"<","0x3C"},
                {">","0x3E"},
                {"|","0x7C"},
                {"\"","0x22"}
            };
            foreach (KeyValuePair<string, string> specialChar in specialCharDic)
            {
                if (str.Contains(specialChar.Key))
                {
                    str = str.Replace(specialChar.Key, specialChar.Value);
                }
            }
            return str;
        }

        public static string GetFileSize(string filePath)
        {
            string result;
            try
            {
                FileInfo fileInfo = new(filePath);
                long fileSizeInBytes = fileInfo.Length;
                result = $"{fileSizeInBytes / 1024:N0} KB";
            }
            catch (Exception ex)
            {
                result = $"获取文件大小失败: {ex.Message}";
            }
            return result;
        }

        public static string TestServerTimeToTimestamp13(string dateStr)
        {
            // 定义日期时间格式
            string format = "yyyy-MM-dd HH:mm:ss";
            // 将字符串解析为DateTime对象
            if (DateTime.TryParseExact(dateStr, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime dateTime))
            {
                // 计算时间戳（毫秒级）
                DateTime epoch = new(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                TimeSpan timeSpan = dateTime.ToUniversalTime() - epoch;
                long timestamp = (long)timeSpan.TotalMilliseconds;
                return timestamp.ToString();
            }
            else
            {
                _logger.Error($"日期时间字符串格式不正确：{dateStr}");
                return "0";
            }
        }
        public static bool CheckInt(string str)
        {
            if (int.TryParse(str, out _))
            {
                return true;
            }
            return false;
        }
        public static List<List<string>>? LinkIpsToList(string ipsJson)
        {
            if (!JsonHelper.IsValidJson(ipsJson)) return null;
            try
            {
                JObject jObject = JObject.Parse(ipsJson);
                var outerList = new List<List<string>>();
                foreach (var outerProperty in jObject)
                {
                    var systemName = outerProperty.Key;
                    if (outerProperty.Value is JObject innerObject)
                    {
                        //循环模块
                        foreach (var innerProperty in innerObject)
                        {
                            var moudelName = string.Empty;
                            moudelName = innerProperty.Key;
                            //循环IP
                            if (innerProperty.Value is JArray array)
                            {
                                var ip = string.Empty;
                                var ipList = new List<string>();
                                foreach (var item in array)
                                {
                                    ipList.Add(item.ToString());
                                }
                                if (ipList.Count > 0)
                                {
                                    var innerList = new List<string>();
                                    ip = IpCompressor.CompressIpList(ipList);
                                    //ip = string.Join(",", ipList);
                                    innerList.Add(systemName);
                                    innerList.Add(moudelName);
                                    innerList.Add(ip);
                                    outerList.Add(innerList);
                                }
                            }
                        }
                    }
                }
                return outerList;
            }
            catch (InvalidCastException)
            {
                return null;
            }
        }

        public static async Task<int> DeleteAllFilesAsync(string directoryPath)
        {
            if (!Directory.Exists(directoryPath))
            {
                _logger.Error($"删除文件：目录不存在: {directoryPath}");
                return 0;
            }

            string[] files = Directory.GetFiles(directoryPath);
            int deletedCount = 0;

            await Task.Run(() =>
            {
                Parallel.ForEach(files, file =>
                {
                    try
                    {
                        File.Delete(file);
                        Interlocked.Increment(ref deletedCount);
                        //_logger.Information($"删除文件：已删除 {Path.GetFileName(file)}");
                    }
                    catch (Exception ex)
                    {
                        _logger.Information($"删除文件：删除失败 {file}: {ex.Message}");
                    }
                });
            });
            _logger.Information($"已删除{directoryPath} {deletedCount} 个文件");
            return deletedCount;
        }
        public static async Task<int> DeleteDatFilesAsync(string directoryPath)
        {
            if (!Directory.Exists(directoryPath))
            {
                _logger.Error($"删除文件：目录不存在: {directoryPath}");
                return 0;
            }

            // 只获取 .dat 文件
            string[] files = Directory.GetFiles(directoryPath, "*.dat");
            int deletedCount = 0;

            if (files.Length == 0)
            {
                _logger.Information($"删除文件：目录中没有 .dat 文件: {directoryPath}");
                return 0;
            }

            await Task.Run(() =>
            {
                Parallel.ForEach(files, file =>
                {
                    try
                    {
                        File.Delete(file);
                        Interlocked.Increment(ref deletedCount);
                        _logger.Information($"删除文件：已删除 {Path.GetFileName(file)}");
                    }
                    catch (Exception ex)
                    {
                        _logger.Error($"删除文件：删除失败 {file}: {ex.Message}");
                    }
                });
            });
            return deletedCount;
        }

        public static List<string?> GetFolders(string directoryPath)
        {

            if (!Directory.Exists(directoryPath))
            {
                _logger.Error($"目录不存在: {directoryPath}");
                throw new DirectoryNotFoundException($"目录不存在: {directoryPath}");
            }
            if (directoryPath == null)
            { 
                _logger.Error("目录路径不能为空");
                throw new ArgumentNullException(nameof(directoryPath), "目录路径不能为空");
            }

            var folderNames = Directory.GetDirectories(directoryPath)
                .Select(Path.GetFileName)
                .Where(name => !string.IsNullOrEmpty(name)).ToList();
                

            if (folderNames.Count == 0)
            {
                _logger.Error($"目录 {directoryPath} 中没有找到任何文件夹。");
                throw new Exception($"目录 {directoryPath} 中没有找到任何文件夹。");
            }
            else if (folderNames == null)
            {
                _logger.Error($"获取目录 {directoryPath} 中的文件夹时发生错误。");
                throw new Exception($"获取目录 {directoryPath} 中的文件夹时发生错误。");
            }
            else
            {
                return folderNames;
            }
        }

        public static async Task<bool> IsPortOpenAsync(string ip, int port, int timeout = 3000)
        {
            try
            {
                using var client = new TcpClient();
                var connectTask = client.ConnectAsync(ip, port);
                var timeoutTask = Task.Delay(timeout);

                var completedTask = await Task.WhenAny(connectTask, timeoutTask);

                if (completedTask == connectTask)
                {
                    await connectTask; // 重新抛出可能发生的异常
                    return true;
                }

                return false;
            }
            catch (SocketException)
            {
                return false;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
            catch
            {
                return false;
            }
        }
        public static async Task<bool> IsPortOpenAsync(string ipPort, int timeout = 3000)
        {
            var parts = ipPort.Split(':');
            if (parts.Length != 2) return false;

            if (!int.TryParse(parts[1], out int port)) return false;

            return await IsPortOpenAsync(parts[0], port, timeout);
        }
        public static int GetWeekdayNumber()
        {
            int today = (int)DateTime.Now.DayOfWeek;
            int mondayBased = today == 0 ? 7 : today;
            return mondayBased;
        }

        public static void OutputRequestInfo(HttpRequest request)
        {
            var fullUrl = $"{request.Scheme}://{request.Host}{request.Path}{request.QueryString}";
            _logger.Information("请求URL: {fullUrl}", fullUrl);
        }
        public static void OutputRequestInfo<T>(HttpRequest request,T body)
        {
            var fullUrl = $"{request.Scheme}://{request.Host}{request.Path}{request.QueryString}";
            _logger.Information("请求URL: {fullUrl}", fullUrl);
            _logger.Information("请求体: {body}", JsonHelper.RequestBodySerialize(body));
        }
        public static void OutputResponseInfo<T>(T body)
        {
            _logger.Information("响应体: {body}", JsonHelper.RequestBodySerialize(body));
        }
    }
}
