using Org.BouncyCastle.Asn1;
using SPBody.Helpers;
using System.Text.Json;
using System.Text.Json.Serialization;
namespace SPBody.Services
{
    public class TaskProgress
    {
        public static async Task<object> Status()
        {

            // 2. 检查是否当前运行的任务
            //bool isCurrentTask = JobState.CaseName == caseName && JobState.Status == "Running";
            bool isCurrentTask = JobState.Status == "Running";

            if (isCurrentTask)
            {
                return new
                {
                    JobState.Status,
                    JobState.CaseName,
                    StartTime = JobState.StartTime?.ToString("yyyy-MM-dd HH:mm:ss"),
                    EndTime = JobState.EndTime?.ToString("yyyy-MM-dd HH:mm:ss"),
                    Elapsed = JobState.Elapsed.ToString(@"hh\:mm\:ss"),
                    JobState.Logs,
                    JobState.Error,
                    JobState.Result
                };
            }

            // 3. 尝试从文件读取
            return LoadFromFile();
        }

        // 启动
        public static async Task StartAsync(string caseName)
        {
            JobState.Status = "Running";
            JobState.CaseName = caseName;
            JobState.StartTime = DateTime.Now;
            JobState.EndTime = null;
            JobState.Logs.Clear();
            JobState.Error = null;
            JobState.Result = null;
            JobState.Logs.Add($"[{DateTime.Now:T}] Start task");
        }
        // 更新
        public static async Task UpdateAsync(string step, string message)
        {
            JobState.Logs.Add($"[{DateTime.Now:T}] {step} {message}");

            // 如果还没标记为运行中，则标记
            //if (JobState.Status != "Running")
            //{
            //    JobState.Status = "Running";
            //}
        }

        // 完成
        public static async Task CompleteAsync(string result)
        {
            JobState.Status = "Completed";
            //JobState.CaseName = caseName;
            JobState.EndTime = DateTime.Now;
            JobState.Result = result;
            JobState.Logs.Add($"[{DateTime.Now:T}] Completed task");
            SaveStatusToFile();
        }

        // 失败
        public static async Task FailAsync(string step, string error)
        {
            JobState.Status = "Failed";
            //JobState.CaseName = caseName;
            JobState.Error = error;
            JobState.EndTime = DateTime.Now;
            JobState.Logs.Add($"[{DateTime.Now:T}] {step} Failed task: {error}");
            JobState.Result = "任务失败";
            SaveStatusToFile();
        }

        // 取消
        public static async Task CancelAsync(string step = "")
        {
            JobState.Status = "Cancelled";
            //JobState.CaseName = caseName;
            JobState.EndTime = DateTime.Now;
            JobState.Logs.Add($"[{DateTime.Now:T}] {step} Cancelled task");
            JobState.Result = "Cancelled task";
            SaveStatusToFile();
        }

        // 清空
        private static void Clear()
        {
            JobState.Status = "Idle";
            JobState.CaseName = null;
        }

        private static readonly JsonSerializerOptions _jsonOptions = new()
        {
            WriteIndented = true,  // 格式化输出，使文件易读
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,  // 驼峰命名
            Converters = { new JsonStringEnumConverter() }  // 枚举处理
        };


        /// <summary>
        /// 将 JobState 写入文件
        /// </summary>
        public static void SaveStatusToFile()
        {
            string statusFile = Tools.GetStatusFilePath();
            try
            {
                // 创建要保存的数据对象（避免保存静态类本身）
                var stateToSave = new
                {
                    JobState.Status,
                    JobState.CaseName,
                    StartTime = JobState.StartTime?.ToString("yyyy-MM-dd HH:mm:ss"),
                    EndTime = JobState.EndTime?.ToString("yyyy-MM-dd HH:mm:ss"),
                    Elapsed = JobState.Elapsed.ToString(@"hh\:mm\:ss"),
                    JobState.Logs,
                    JobState.Error,
                    JobState.Result,
                    GenTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
                };

                // 序列化为 JSON
                string json = JsonSerializer.Serialize(stateToSave, _jsonOptions); 

                // 写入文件
                File.WriteAllText(statusFile, json);
                Clear();
                
                Console.WriteLine($"状态已保存到: {statusFile}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"保存失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 从文件读取并恢复 JobState
        /// </summary>
        public static object LoadFromFile()
        {
            try
            {
                string filePath = Tools.GetStatusFilePath();
                if (!File.Exists(filePath))
                {
                    using (File.Create(filePath)) { }
                    return new { Message = "当前无状态信息" };
                }

                string json = File.ReadAllText(filePath);
                var loadedState = JsonSerializer.Deserialize<JobStateData>(json, _jsonOptions); 

                if (loadedState != null)
                {
                    // 恢复状态
                    return new
                    {
                        loadedState.Status,
                        loadedState.CaseName,
                        loadedState.StartTime,
                        loadedState.EndTime,
                        loadedState.Elapsed,
                        loadedState.Logs,
                        loadedState.Error,
                        loadedState.Result,
                        loadedState.GenTime
                    };
                }
                else
                {
                    return new { Message = "状态文件无内容" };
                }
            }
            catch (Exception ex)
            {
                return new { Error = ex.Message };
            }
        }
    }

    public static class JobState
    {
        public static string Status { get; set; } = "Idle";
        public static string? CaseName { get; set; }
        public static DateTime? StartTime { get; set; }
        public static DateTime? EndTime { get; set; }
        public static List<string> Logs { get; set; } = [];
        public static string? Error { get; set; }
        public static string? Result { get; set; }
        public static TimeSpan Elapsed
        {
            get
            {
                //if (StartTime == DateTime.MinValue)
                if (!StartTime.HasValue)
                    return TimeSpan.Zero;

                // 如果任务已结束，用结束时间减开始时间
                if (EndTime.HasValue)
                    return EndTime.Value - StartTime.Value;
                
                // 如果任务还在运行，用当前时间减开始时间
                return DateTime.Now - StartTime.Value;
            }
        }
    }
    // 用于反序列化的数据类
    public class JobStateData
    {
        public string? Status { get; set; }
        public string? CaseName { get; set; }
        public string? StartTime { get; set; }
        public string? EndTime { get; set; }
        public string? Elapsed { get; set; }
        public List<string>? Logs { get; set; }
        public string? Error { get; set; }
        public string? Result { get; set; }
        public string? GenTime { get; set; }
    }
}
