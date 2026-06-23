using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Org.BouncyCastle.Asn1.Ocsp;
using Serilog;
using Serilog.Core;
using SPBody.Models;
using SPBody.Services;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text.Json;
using static SkiaSharp.HarfBuzz.SKShaper;
using static SPBody.Helpers.EntityClass;
using ILogger = Serilog.ILogger;

namespace SPBody.Helpers
{
    public class JsonHelper
    {
        private static readonly ILogger _logger = Log.ForContext<JsonHelper>();

        public static bool IsValidJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return false;

            try
            {
                JToken.Parse(json);
                return true;
            }
            catch (JsonReaderException)
            {
                return false;
            }
        }

        public static T? DeserializeJson<T>(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return default;
            }

            try
            {
                return System.Text.Json.JsonSerializer.Deserialize<T>(json);
            }
            catch (JsonReaderException ex)
            {
                _logger.Error($"JSON 反序列化失败: {ex.Message}, JSON: {json}");
                return default;
            }
        }

        //请求包体格式化
        public static string RequestBodySerialize<T>(T request)
        {
            return SerializeToJson<T>(request, JsonNamingPolicy.CamelCase);
        }

        public static string SerializeToJson<T>(T obj, JsonNamingPolicy? policy = null)
        {
            if (obj == null)
            {
                return string.Empty;
            }
            try
            {
                if (policy == null)
                {
                    return System.Text.Json.JsonSerializer.Serialize(obj);
                }
                else
                {
                    JsonSerializerOptions options = new()
                    {
                        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping, 
                        PropertyNamingPolicy = policy
                    };
                    return System.Text.Json.JsonSerializer.Serialize(obj, options);
                }
            }
            catch (JsonReaderException ex)
            {
                _logger.Error($"JSON 序列化失败: {ex.Message}, 类型: {typeof(T).Name}");
                return string.Empty;
            }
        }


        public static string JsonGetValue(string key, string json)
        {
            if (!IsValidJson(json))
                return string.Empty;

            try
            {
                JObject jo = JObject.Parse(json);
                return jo.TryGetValue(key, out JToken? value) ? value?.ToString() ?? string.Empty : string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        public static string JsonGetValueByPath(string jsonPath, string json)
        {
            if (!IsValidJson(json))
                return string.Empty;

            try
            {
                
                JToken token = JToken.Parse(json);
                JToken? result = token.SelectToken(jsonPath);
                return result != null ? result.ToString() : string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }
        public static string JsonSetValueByPath(string jsonPath, string json, object newValue)
        {
            if (!IsValidJson(json))
                return json;

            try
            {
                JToken token = JToken.Parse(json);
                JToken? targetToken = token.SelectToken(jsonPath);

                if (targetToken != null)
                {
                    targetToken.Replace(JToken.FromObject(newValue));
                    return token.ToString(Formatting.None);
                }

                return json;
            }
            catch
            {
                return json;
            }
        }

        public static JObject? TryParseToJObject(string json)
        {
            if (!IsValidJson(json))
                return null;
            try
            {
                return JObject.Parse(json); ;
            }
            catch (JsonReaderException ex)
            {
                _logger.Warning($"{json} JSON解析失败: {ex.Message}");
                return null;
            }
        }
        public static List<JObject> JsonArrToObjList(string json)
        {
            // 验证是否为有效JSON
            if (!IsValidJson(json))
                return [];

            try
            {
                JArray jArray = JArray.Parse(json);

                // 2. 使用 LINQ 简化，并过滤非 JObject 的元素
                return jArray.OfType<JObject>().ToList();
            }
            catch (Exception ex)
            {
                _logger.Warning($"{json} JSON解析失败: {ex.Message}");
                return [];
            }
        }


        #region AGG 数据解析

        public static List<AggProperties> ParseAggData(string json)
        {
            try
            {
                return JsonConvert.DeserializeObject<List<AggProperties>>(json)
                       ?? [];
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "解析性能报告失败");
                return [];
            }
        }
        public static List<InfluxService.InfluxAggData> ParseAggData2(string json)
        {
            try
            {
                return JsonConvert.DeserializeObject<List<InfluxService.InfluxAggData>>(json)
                       ?? [];
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "解析性能报告失败");
                return [];
            }
        }
        #endregion

        #region TPS 数据解析

        public class TpsReport
        {
            public DateTime Time { get; set; }
            public double Value { get; set; }

            public TpsReport(DateTime time, double value)
            {
                Time = time;
                Value = value;
            }
        }
        public class TpsResponse
        {
            public List<TpsReport> SuccessfulTransactions { get; set; } = [];
            public List<TpsReport> FailedTransactions { get; set; } = [];
            public bool HasData => SuccessfulTransactions.Count > 0 || FailedTransactions.Count > 0;

        }
        private static List<TpsReport> ParseTpsDataPoints(JArray array)
        {
            var points = new List<TpsReport>();

            foreach (var item in array)
            {
                if (item is JArray data && data.Count >= 2)
                {
                    var time = DateTime.Parse(data[0].ToString());
                    var value = Convert.ToDouble(data[1]);
                    points.Add(new TpsReport(time, value));
                }
            }

            return points;
        }
        public static TpsResponse ParseTpsData(string json)
        {
            var result = new TpsResponse();

            try
            {
                var jObject = JObject.Parse(json);

                // 解析成功的事务
                if (jObject["Successful Transactions per Second"] is JArray successArray)
                {
                    result.SuccessfulTransactions = ParseTpsDataPoints(successArray);
                }

                // 解析失败的事务
                if (jObject["Failed Transactions per Second"] is JArray failedArray)
                {
                    result.FailedTransactions = ParseTpsDataPoints(failedArray);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"解析TPS数据失败: {ex.Message}");
            }

            return result;
        }

        #endregion

        #region 监控 数据解析
        /// <summary>
        /// 解析监控数据并返回6个ChartData对象
        /// </summary>
        public static List<PromChartData> ParsePromData(string json)
        {
            var chartsData = new List<PromChartData>();

            try
            {
                var monitorData =  ParseMonitorData(json);

                // 按顺序添加6个图表（跳过netCardType）
                AddChartIfExists(monitorData, MonitorDataType.UsedCPU, chartsData,
                    "CPU Usage (%)", "Time", "CPU %", "CPU Usage(%)");

                AddChartIfExists(monitorData, MonitorDataType.UsedMEM, chartsData,
                    "Memory Usage (%)", "Time", "Memory %", "Memory Usage(%)");

                AddChartIfExists(monitorData, MonitorDataType.UsedNETr, chartsData,
                    "Network Receive (bits/s)", "Time", "bits/s", "Network Receive(Mb/s)");

                AddChartIfExists(monitorData, MonitorDataType.UsedNETw, chartsData,
                    "Network Send (bits/s)", "Time", "bits/s", "Network Send(Mb/s)");

                AddChartIfExists(monitorData, MonitorDataType.UsedDISKr, chartsData,
                    "Disk Read (bytes/s)", "Time", "Bytes/s", "Disk Read(KB/s)");

                AddChartIfExists(monitorData, MonitorDataType.UsedDISKw, chartsData,
                    "Disk Write (bytes/s)", "Time", "Bytes/s", "Disk Write(KB/s)");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"解析监控数据失败: {ex.Message}");
            }

            return chartsData;
        }
        public static MetricsResponse ParseArchiverPromData(string json)
        {
            var promRows = ParsePromData(json);
            string[] timeLabels = promRows[0].TimeLabels;
            double[] cpuValue = promRows[0].YValues;
            double[] memvalue = promRows[1].YValues;
            double[] netrValue = promRows[2].YValues;
            double[] netwValue = promRows[3].YValues;
            double[] diskrValue = promRows[4].YValues;
            double[] diskwValue = promRows[5].YValues;
            return  new MetricsResponse
            {
                Time = timeLabels,
                Cpu = cpuValue,
                Mem = memvalue,
                Netr = netrValue,
                Netw = netwValue,
                Diskr = diskrValue,
                Diskw = diskwValue
            };
        }
        public static PromStatusResponse ParseArchiverPromDataAvg(string ip, string json)
        {
            var promRows = ParsePromData(json);
            string? cpuValue = promRows[0].YValues.Length != 0 ? Math.Round(promRows[0].YValues.Average(), 2) + "%" : null;
            string? memvalue = promRows[1].YValues.Length != 0 ? Math.Round(promRows[1].YValues.Average(), 2) + "%" : null;
            string? netrValue = promRows[2].YValues.Length != 0 ? Math.Round(promRows[2].YValues.Average(), 2) + "Mb/s" : null;
            string? netwValue = promRows[3].YValues.Length != 0 ? Math.Round(promRows[3].YValues.Average(), 2) + "Mb/s" : null;
            string? diskrValue = promRows[4].YValues.Length != 0 ? Math.Round(promRows[4].YValues.Average(), 2) + "KB/s" : null;
            string? diskwValue = promRows[5].YValues.Length != 0 ? Math.Round(promRows[5].YValues.Average(), 2) + "KB/s" : null;
            return new PromStatusResponse
            {
                Ip = ip,
                Cpu = cpuValue,
                Mem = memvalue,
                Netr = netrValue,
                Netw = netwValue,
                Diskr = diskrValue,
                Diskw = diskwValue
            };
        }


        private static void ParseMonitorType(JToken results, MonitorDataType type, Dictionary<MonitorDataType, (double[] timestamps, double[] values, DateTime[] dateTimes)> result)
        {
            try
            {
                // 使用扩展方法获取正确的键名
                var typeName = type.GetEnumMemberValue();
                var typeData = results[typeName];

                // 其余代码保持不变...
                if (typeData == null)
                {
                    Console.WriteLine($"未找到 {typeName} 数据");
                    return;
                }

                //var status = typeData["status"]?.Value<int>();
                //if (status != 200)
                //{
                //    Console.WriteLine($"{typeName} 数据状态异常: {status}");
                //    return;
                //}

                var frames = typeData["frames"];
                if (frames == null || !frames.HasValues)
                {
                    Console.WriteLine($"{typeName} 没有数据帧");
                    return;
                }

                foreach (var frame in frames)
                {
                    var data = frame["data"];
                    if (data == null) continue;

                    var values = data["values"];
                    if (values == null || !values.HasValues)
                    {
                        // 有些数据类型可能没有数据（如netCardType）
                        continue;
                    }

                    // 获取时间戳数组和值数组
                    var timestampsArray = values[0] as JArray;
                    var valuesArray = values[1] as JArray;

                    if (timestampsArray == null || valuesArray == null)
                        continue;

                    var timestamps = timestampsArray.Select(t => t.Value<double>()).ToArray();
                    //var numericValues = valuesArray.Select(v => v.Value<double>()).ToArray();

                    // 根据数据类型进行单位转换，网络数据转换为bits/s，磁盘数据保持bytes/s，CPU和内存保持百分比
                    double divisor = typeName.Contains("NET") ? 1000000 : typeName.Contains("DISK") ? 1000 : 1;
                    //返回指标为null则补0
                    var numericValues = valuesArray.Select(v =>
                    {
                        // 检查是否为 null 或 Null 类型的 JToken
                        if (v == null || v.Type == JTokenType.Null)
                            return 0;

                        try
                        {
                            return Math.Round(v.Value<double>() / divisor, 2);
                        }
                        catch
                        {
                            return 0;
                        }
                    }).ToArray();

                    var dateTimes = timestamps.Select(t => DateTimeOffset.FromUnixTimeMilliseconds((long)t).LocalDateTime).ToArray();

                    result[type] = (timestamps, numericValues, dateTimes);
                    Console.WriteLine($"成功解析 {typeName}: {numericValues.Length} 个数据点");
                    break; // 只取第一个实例
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"解析 {type} 失败: {ex.Message}");
            }
        }
        private static Dictionary<MonitorDataType, (double[] timestamps, double[] values, DateTime[] dateTimes)> ParseMonitorData(string json)
        {
            var result = new Dictionary<MonitorDataType, (double[] timestamps, double[] values, DateTime[] dateTimes)>();

            try
            {
                var jObject = JObject.Parse(json);
                var results = jObject["results"];

                if (results == null)
                    return result;

                // 解析每种监控数据
                ParseMonitorType(results, MonitorDataType.UsedCPU, result);
                ParseMonitorType(results, MonitorDataType.UsedMEM, result);
                ParseMonitorType(results, MonitorDataType.UsedDISKr, result);
                ParseMonitorType(results, MonitorDataType.UsedDISKw, result);
                ParseMonitorType(results, MonitorDataType.UsedNETr, result);
                ParseMonitorType(results, MonitorDataType.UsedNETw, result);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"解析监控数据失败: {ex.Message}");
            }

            return result;
        }
        private static void AddChartIfExists(Dictionary<MonitorDataType, (double[] timestamps, double[] values, DateTime[] dateTimes)> monitorData, MonitorDataType type, List<PromChartData> chartsData,
            string yLabel,string xLabel,string yAxisLabel,string title)
        {
            if (monitorData.ContainsKey(type))
            {
                var data = monitorData[type];
                chartsData.Add(new PromChartData
                {
                    XValues = Enumerable.Range(0, data.values.Length).Select(i => (double)i).ToArray(),
                    YValues = data.values,
                    TimeLabels = data.dateTimes.Select(t => t.ToString("HH:mm:ss")).ToArray(),
                    Title = title,
                    XLabel = xLabel,
                    YLabel = yLabel
                });
            }
            else
            {
                Console.WriteLine($"警告：未找到 {type} 数据");
                // 添加空数据占位
                chartsData.Add(new PromChartData
                {
                    XValues = Array.Empty<double>(),
                    YValues = Array.Empty<double>(),
                    TimeLabels = Array.Empty<string>(),
                    Title = title,
                    XLabel = xLabel,
                    YLabel = yLabel
                });
            }
        }
        public enum MonitorDataType
        {
            [EnumMember(Value = "usedCPU")]
            UsedCPU,

            [EnumMember(Value = "usedMEM")]
            UsedMEM,

            [EnumMember(Value = "usedDISKr")]
            UsedDISKr,

            [EnumMember(Value = "usedDISKw")]
            UsedDISKw,

            [EnumMember(Value = "usedNETr")]
            UsedNETr,

            [EnumMember(Value = "usedNETw")]
            UsedNETw
        }
        #endregion

        #region 包速 数据解析
        public static CounterChartData ParseCounterData(string title, string json)
        {
            try
            {
                var obj = TryParseToJObject(json);
                if (obj == null)
                {
                    _logger.Warning($"无效的JSON格式: {json}");
                    return new CounterChartData
                    {
                        XValues = [],
                        YValues = [],
                        TimeLabels = [],
                        Title = ""
                    };
                }
                var values = obj["results"]?["A"]?["frames"]?[0]?["data"]?["values"];
                if (values == null || values.Type != Newtonsoft.Json.Linq.JTokenType.Array)
                    throw new Exception("无法找到values数组");

                var timeArray = values[0] as Newtonsoft.Json.Linq.JArray;
                var dataArray = values[1] as Newtonsoft.Json.Linq.JArray;

                var timeValues = timeArray?.Select(x => (double)(long)x).ToArray() ?? [];
                //var dataValues = dataArray?.Select(x => (double)x).ToArray() ?? [];
                var dataValues = dataArray?.Select(x => Math.Round((double)x, 2)).ToArray() ?? [];


                var timeLabels = timeValues.Select(t =>
                    DateTimeOffset.FromUnixTimeMilliseconds((long)t)
                        .LocalDateTime
                        .ToString("HH:mm:ss")
                ).ToArray();

                return new CounterChartData
                {
                    XValues = timeValues,
                    YValues = dataValues,
                    TimeLabels = timeLabels,
                    Title = title
                };
            }
            catch (Exception)
            {
                return new CounterChartData
                {
                    XValues = [],
                    YValues = [],
                    TimeLabels = [],
                    Title = ""
                };
            }
        }

        public static SpeedResponse? ParseArchiverCounterData(string json)
        {
            if(!IsValidJson(json))
            {
                _logger.Warning($"无效的JSON格式: {json}");
                return null;
            }
            var counterData = ParseCounterData("", json);
            if (counterData.YValues.Length == 0 || counterData.TimeLabels.Length == 0)
            {
                _logger.Warning($"解析包速数据失败，数据点数量为0");
                return null;
            }
            string[] timeLabels = counterData.TimeLabels;
            double[] speed = counterData.YValues;
            return new SpeedResponse
            {
                Time = timeLabels,
                Speed = speed
            };
        }

        #endregion

    }
    public static class EnumExtensions
    {
        public static string GetEnumMemberValue(this Enum enumValue)
        {
            var fieldInfo = enumValue.GetType().GetField(enumValue.ToString());
            var attribute = fieldInfo?.GetCustomAttribute<EnumMemberAttribute>();
            return attribute?.Value ?? enumValue.ToString();
        }
    }

    public class MetricsResponse
    {
        public string[] Time { get; set; } = [];
        public double[]? Cpu { get; set; }
        public double[]? Mem { get; set; }
        public double[]? Netr { get; set; }
        public double[]? Netw { get; set; }
        public double[]? Diskr { get; set; }
        public double[]? Diskw { get; set; }
    }

    public class PromStatusResponse
    {
        public string? Ip { get; set; }
        public string? Cpu { get; set; }
        public string? Mem { get; set; }
        public string? Netr { get; set; }
        public string? Netw { get; set; }
        public string? Diskr { get; set; }
        public string? Diskw { get; set; }
    }

    public class SpeedResponse
    {
        public string[] Time { get; set; } = [];
        public double[]? Speed { get; set; }
    }
}
