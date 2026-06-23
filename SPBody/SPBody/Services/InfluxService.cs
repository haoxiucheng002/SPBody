using InfluxDB.Client;
using Serilog;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using ILogger = Serilog.ILogger;

namespace SPBody.Services
{

    public class InfluxService(string url, string database)
    {
        private readonly InfluxDBClient _client = new(url);
        private readonly string _database = database;
        private readonly string _baseUrl = url;
        private readonly string TIMEZONE = "Asia/Shanghai";
        private static readonly ILogger _logger = Log.ForContext<TestServerAPI>();

        #region 连接查询
        // 使用 InfluxQL 查询
        private async Task<JsonNode?> QueryInfluxQLAsync(string influxQL)
        {
            using var httpClient = new HttpClient();
            string queryUrl = $"{_baseUrl}/query?db={_database}&q={Uri.EscapeDataString(influxQL)}";
            var response = await httpClient.GetAsync(queryUrl);
            response.EnsureSuccessStatusCode();
            var jsonString = await response.Content.ReadAsStringAsync();
            return JsonNode.Parse(jsonString);
        }
        #endregion

        #region 时间计算
        //TestTime
        private async Task<string> GetTestStartTimeAsync(string application)
        {
            string influxQL = $@"
                SELECT 
	                text
                FROM events 
                WHERE 
                    application = '{application}' AND 
                    text =~ /.*started/ 
                ORDER BY time ASC 
                LIMIT 1
                tz('{TIMEZONE}');    
            ";
            var json = await QueryInfluxQLAsync(influxQL);
            string? timeString = await GetTime(json!);
            if (timeString != null)
            {
                return timeString ?? string.Empty;
            }
            throw new Exception("InfluxDb中无数据(startTime is null)");
        }
        private async Task<string> GetTestEndTimeAsync(string application)
        {
            string influxQL = $@"
                SELECT 
	                text
                FROM events 
                WHERE 
                    application = '{application}' AND 
                    text =~ /.*ended/ 
                ORDER BY time DESC 
                LIMIT 1
                tz('{TIMEZONE}');        
            ";
            var json = await QueryInfluxQLAsync(influxQL);
            string? timeString = await GetTime(json!);

            if (string.IsNullOrEmpty(timeString))
            {
                // 压测中没有结束时间，结束后才会有，取当前时间
                timeString = DateTimeOffset.Now.ToString("yyyy-MM-ddTHH:mm:ss.fffK");
            }
            // 确保输出时明确为 UTC 格式（保留 Z）
            return timeString;
        }
        private static async Task<string?> GetTime(JsonNode json)
        {
            string? timeString = null;
            try
            {
                timeString = json["results"]?[0]?["series"]?[0]?["values"]?[0]?[0]?.GetValue<string>();
            }
            catch (KeyNotFoundException)
            {
                _logger.Error("查询结果中缺少预期的属性");
            }
            catch (IndexOutOfRangeException)
            {
                _logger.Error("查询结果数组索引超出范围");
            }
            catch (InvalidOperationException)
            {
                _logger.Error("值类型不正确");
            }

            return timeString;
        }
        private static int GetTotalSeconds(string application, string startTimeStr, string endTimeStr)
        {
            DateTime startTime = DateTime.Parse(startTimeStr);
            DateTime endTime = DateTime.Parse(endTimeStr);
            int totalSeconds = (int)(endTime - startTime).TotalSeconds;
            _logger.Information($"StartTime: {application} {startTime}");
            _logger.Information($"EndTime: {application} {endTime}");
            _logger.Information($"TotalSeconds: {application} {totalSeconds}");
            return totalSeconds;
        }
        #endregion

        #region AGG
        // 获取聚合数据
        public async Task<List<InfluxAggData>> GetAggregatedDataAsync(string application)
        {
            var startTime = await GetTestStartTimeAsync(application);
            var endTime = await GetTestEndTimeAsync(application);
            double totalSeconds = GetTotalSeconds(application, startTime, endTime);

            string endTimeCondition = string.IsNullOrEmpty(endTime)
                ? "now()"
                : $"'{endTime}'";

            string influxQL = $@"
                SELECT 
                    sum(count) as sample, 
                    count(count), 
                    mean(avg) as avg, 
                    MEDIAN(avg) as median, 
                    sum(countError) as error, 
                    max(max), 
                    min(min), 
	                mean(""pct90.0"") as pct90,
	                mean(""pct95.0"") as pct95,
	                mean(""pct99.0"") as pct99,
                    sum(rb) / {totalSeconds} / 1024 as rb, 
                    sum(sb) / {totalSeconds} / 1024 as sb, 
                    sum(hit) / {totalSeconds} as tps 
                FROM jmeter 
                WHERE 
                    statut='all' AND 
                    time >= '{startTime}' AND 
                    time <= {endTimeCondition} AND
                    application = '{application}' AND 
                    transaction !='internal' 
                GROUP BY transaction 
                FILL(0)
                ORDER BY time ASC 
                tz('{TIMEZONE}');
            ";

            string influxQL_err = $@"
                SELECT 
                    sum(count) as error 
                FROM jmeter 
                WHERE 
                    statut='ko' AND 
                    time >= '{startTime}' AND 
                    time <= {endTimeCondition} AND
                    application = '{application}' AND 
                    transaction !='internal' 
                GROUP BY transaction 
                tz('{TIMEZONE}');
            ";

            _logger.Information($"influxQL: {influxQL}");
            _logger.Information($"influxQL_err: {influxQL_err}");

            // 发送请求
            var response = await QueryInfluxQLAsync(influxQL);
            var response_err = await QueryInfluxQLAsync(influxQL_err);

            if (response != null)
            {

                // 更新Min Max
                response = UpdateAllRowMinMax(response!);
                // 更新响应时间小数
                response = RemoveDecimalsFromStats(response!);

            }
            var errorDict = ParseErrorToDic(response_err);

            var result = ParseAgg(response, errorDict);
            return result;
        }
        #endregion

        #region TIMES
        public async Task<JsonNode?> GetTimesAsync(string application)
        {
            var startTimeStr = await GetTestStartTimeAsync(application);
            var endTimeStr = await GetTestEndTimeAsync(application);
            int totalSeconds = GetTotalSeconds(application, startTimeStr, endTimeStr);
            int interval = CalculateInterval(totalSeconds);

            DateTime startTime = DateTime.Parse(startTimeStr);
            DateTime endTime = DateTime.Parse(endTimeStr);

            List<string> timeList = [];

            while (startTime <= endTime)
            {
                timeList.Add(startTime.ToString("yyyy-MM-ddTHH:mm:ss.fffzzz"));
                startTime = startTime.AddSeconds(5);
            }
            //补齐结束时间
            timeList.Add(endTime.ToString("yyyy-MM-ddTHH:mm:ss.fffzzz"));


            DateTime dt = DateTime.Parse(startTimeStr);
            string startTimeFormatted = dt.ToString("yyyy-MM-dd HH:mm:ss");

            DateTime dt2 = DateTime.Parse(endTimeStr);
            string endTimeFormatted = dt2.ToString("yyyy-MM-dd HH:mm:ss");

            InfluxTimesData timesData = new()
            {
                Start = startTimeFormatted,
                Granularity = interval,
                Points = timeList,
                End = endTimeFormatted,
                StartTime = startTimeStr,
                EndTime = endTimeStr,
            };
            return JsonSerializer.SerializeToNode(timesData);
        }
        #endregion

        #region COUNT
        public async Task<JsonNode?> GetCountAsync(string application)
        {
            var startTime = await GetTestStartTimeAsync(application);
            var endTime = await GetTestEndTimeAsync(application);
            string endTimeCondition = string.IsNullOrEmpty(endTime)
                ? "now()"
                : $"'{endTime}'";

            string influxQL_error = $@"
                SELECT 
	                sum(count) as errRequest
                FROM jmeter 
                WHERE 1=1
                    AND time >= '{startTime}' 
                    AND time <= {endTimeCondition} 
                    AND application = '{application}' 
                    AND transaction != 'all'
                    AND statut= 'ko'
                GROUP BY 
                    transaction
                tz('{TIMEZONE}');
            ";

            string influxQL_sum = $@"
                SELECT 
	                sum(count) as sumRequest
                FROM jmeter 
                WHERE 1=1
                    AND time >= '{startTime}' 
                    AND time <= {endTimeCondition} 
                    AND application = '{application}' 
                    AND transaction != 'all'
                    AND statut= 'all'
                GROUP BY 
                    transaction
                tz('{TIMEZONE}');
            ";

            var response_sum = await QueryInfluxQLAsync(influxQL_sum);
            var response_error = await QueryInfluxQLAsync(influxQL_error);
            var errDic = ParseTransactionToDictionary(response_error);
            var sumDic = ParseTransactionToDictionary(response_sum);

            InfluxCountData countData = new()
            {
                Count = sumDic,
                CountError = errDic
            };


            return JsonSerializer.SerializeToNode(countData);
        }
        public static Dictionary<string, double> ParseTransactionToDictionary(JsonNode? rootNode)
        {
            var result = new Dictionary<string, double>();
            double allTotal = 0;  // 用于累加所有值

            try
            {
                JsonArray? seriesArray = rootNode?["results"]?[0]?["series"]?.AsArray();

                if (seriesArray == null)
                {
                    result["all"] = allTotal;
                    return result;
                }

                foreach (JsonNode? seriesItem in seriesArray)
                {
                    if (seriesItem == null) continue;

                    // 获取 transaction
                    string transaction = seriesItem["tags"]?["transaction"]?.GetValue<string>() ?? "";
                    if (string.IsNullOrEmpty(transaction)) continue;

                    // 获取 values 中的数值
                    JsonArray? valuesArray = seriesItem["values"]?.AsArray();
                    if (valuesArray == null) continue;

                    double totalValue = 0;
                    foreach (JsonNode? valueItem in valuesArray)
                    {
                        if (valueItem is JsonArray valueArr && valueArr.Count >= 2)
                        {
                            double value = valueArr[1]?.GetValue<double>() ?? 0;
                            totalValue += value;
                        }
                    }

                    // 存入字典（如果已存在则累加）
                    if (result.ContainsKey(transaction))
                        result[transaction] += totalValue;
                    else
                        result[transaction] = totalValue;

                    // 累加到总和中
                    allTotal += totalValue;
                }

                // 添加 all 键
                result["all"] = allTotal;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"解析失败: {ex.Message}");
            }

            return result;
        }
        #endregion

        #region ERROR_INFO
        public async Task<JsonNode?> GetErrorInfoAsync(string application)
        {
            var startTime = await GetTestStartTimeAsync(application);
            var endTime = await GetTestEndTimeAsync(application);
            string endTimeCondition = string.IsNullOrEmpty(endTime)
                ? "now()"
                : $"'{endTime}'";
            //总请求量
            string influxQL_totalCount = $@"
                    SELECT 
	                    sum(count) as sumRequest
                    FROM jmeter 
                    WHERE 1=1
                        AND time >= '{startTime}' 
                        AND time <= {endTimeCondition} 
                        AND application = '{application}' 
                        AND transaction != 'internal'
                        AND statut= ''
                    GROUP BY 
                        transaction
                    tz('{TIMEZONE}');
                ";
            string influxQL_errorDetails = $@"
                    SELECT 
	                    sum(count)  
                    FROM jmeter 
                    WHERE 1=1
                        AND time >= '{startTime}' 
                        AND time <= {endTimeCondition} 
                        AND application = '{application}' 
                        AND transaction != 'internal'
                        AND statut= ''
                    GROUP BY 
                        transaction, responseCode, responseMessage
                    tz('{TIMEZONE}');
                ";

            _logger.Information($"influxQL_totalCount: {influxQL_totalCount}");
            _logger.Information($"influxQL_errorDetails: {influxQL_errorDetails}");

            var response_totalCount = await QueryInfluxQLAsync(influxQL_totalCount);
            var response_errorDetails = await QueryInfluxQLAsync(influxQL_errorDetails);

            List<InfluxErrorCountDetails> countDetails = ParseErrorCountList(response_totalCount);
            List<InfluxErrorTransaction> transactionDetails = ParseErrorTransactionList(response_errorDetails);
            InfluxErrorInfo errorInfo = new()
            {
                Count = countDetails,
                Transaction = transactionDetails
            };
            return JsonSerializer.SerializeToNode(errorInfo);
        }
        #endregion

        #region THROUGHPUT
        public async Task<JsonNode?> GetThroughputAsync(string application)
        {
            var startTime = await GetTestStartTimeAsync(application);
            var endTime = await GetTestEndTimeAsync(application);
            int totalSeconds = GetTotalSeconds(application, startTime, endTime);
            int interval = CalculateInterval(totalSeconds);
            string endTimeCondition = string.IsNullOrEmpty(endTime)
                ? "now()"
                : $"'{endTime}'";
            string influxQL = $@"
                SELECT
	                sum(""count"") / {interval}
                FROM jmeter
                WHERE 1=1
                    AND time >= '{startTime}' 
                    AND time <= {endTimeCondition} 
                    AND application = '{application}' 
	                AND transaction = 'all'
                group by time({interval}s) fill(0)
                tz('{TIMEZONE}');
            ";
            _logger.Information($"influxQL: {influxQL}");

            var response = await QueryInfluxQLAsync(influxQL);
            var result = ParseSingleLine(response);
            return result;
        }
        #endregion

        #region TRANSACTION_TPS_SPLIT
        public async Task<JsonNode?> GetTransactionTpsSplitAsync(string application)
        {
            var startTime = await GetTestStartTimeAsync(application);
            var endTime = await GetTestEndTimeAsync(application);
            int totalSeconds = GetTotalSeconds(application, startTime, endTime);
            int interval = CalculateInterval(totalSeconds);
            string endTimeCondition = string.IsNullOrEmpty(endTime)
                ? "now()"
                : $"'{endTime}'";
            string influxQL = $@"
                SELECT
	                sum(""count"") / {interval}
                FROM jmeter
                WHERE 1=1
                    AND time >= '{startTime}' 
                    AND time <= {endTimeCondition} 
                    AND application = '{application}' 
	                AND statut != ''
	                AND statut != 'all'
                group by time({interval}s), transaction, statut fill(0)
                tz('{TIMEZONE}');
            ";
            _logger.Information($"influxQL: {influxQL}");
            var response = await QueryInfluxQLAsync(influxQL);
            var result = ParseSubTps(response);
            return result;
        }
        #endregion

        #region TOTAL_TPS_SPLIT
        public async Task<JsonNode?> GetTotalTpsSplitAsync(string application)//totalTpsSplit
        {
            var startTime = await GetTestStartTimeAsync(application);
            var endTime = await GetTestEndTimeAsync(application);
            int totalSeconds = GetTotalSeconds(application, startTime, endTime);
            int interval = CalculateInterval(totalSeconds);
            string endTimeCondition = string.IsNullOrEmpty(endTime)
                ? "now()"
                : $"'{endTime}'";
            string influxQL = $@"
                SELECT
	                sum(""count"") / {interval}- sum(""countError"")  / {interval} AS ""Successful Transactions per Second"" ,  sum(""countError"") / {interval}  AS  ""Failed Transactions per Second""
                FROM jmeter
                WHERE 1=1
                    AND time >= '{startTime}' 
                    AND time <= {endTimeCondition} 
                    AND application = '{application}' 
	                AND transaction = 'all'
                group by time({interval}s) fill(0)
                tz('{TIMEZONE}');
            ";
            _logger.Information($"influxQL: {influxQL}");

            var response = await QueryInfluxQLAsync(influxQL);
            var result = ParseSumTps(response);

            return result;
        }
        public static JsonNode? CombineAsArray(JsonNode? node1, JsonNode? node2)
        {
            if (node1 == null && node2 == null) return null;

            var mergedObject = new JsonObject();

            // 将第一个对象的属性添加到合并对象中
            if (node1 is JsonObject obj1)
            {
                foreach (var prop in obj1)
                {
                    mergedObject[prop.Key] = prop.Value?.DeepClone();
                }
            }
            // 如果 node1 是其他类型（如 JsonValue），可以直接赋值
            else if (node1 != null)
            {
                mergedObject["data1"] = node1.DeepClone();
            }

            // 将第二个对象的属性添加到合并对象中
            if (node2 is JsonObject obj2)
            {
                foreach (var prop in obj2)
                {
                    mergedObject[prop.Key] = prop.Value?.DeepClone();
                }
            }
            else if (node2 != null)
            {
                mergedObject["data2"] = node2.DeepClone();
            }

            return mergedObject;
        }
        #endregion

        #region ERROR
        public async Task<JsonNode?> GetErrorAsync(string application)
        {
            var startTime = await GetTestStartTimeAsync(application);
            var endTime = await GetTestEndTimeAsync(application);
            int totalSeconds = GetTotalSeconds(application, startTime, endTime);
            int interval = CalculateInterval(totalSeconds);
            string endTimeCondition = string.IsNullOrEmpty(endTime)
                ? "now()"
                : $"'{endTime}'";
            string influxQL = $@"
                SELECT 
	               sum(countError) / {interval}
                FROM jmeter 
                WHERE 1=1
                    AND time >= '{startTime}' 
                    AND time <= {endTimeCondition} 
                    AND application = '{application}' 
                    AND transaction = 'all'
                    AND statut= 'all'
                GROUP BY 
                    time({interval}s), transaction fill(0)
                tz('{TIMEZONE}');
            ";

            string influxQL2 = $@"
                SELECT 
	               sum(count) / {interval}
                FROM jmeter 
                WHERE 1=1
                    AND time >= '{startTime}' 
                    AND time <= {endTimeCondition} 
                    AND application = '{application}' 
                    AND transaction != 'all'
                    AND statut= 'ko'
                GROUP BY 
                    time({interval}s), transaction fill(0)
                tz('{TIMEZONE}');
            ";


            _logger.Information($"influxQL: {influxQL}");
            var response = await QueryInfluxQLAsync(influxQL);
            var response2 = await QueryInfluxQLAsync(influxQL2);
            var result = ParseSingleLine(response);
            var result2 = ParseSubTps2(response2);
            var combinedResult = CombineAsArray(result, result2);
            return combinedResult;
        }
        #endregion

        #region Other
        public async Task<JsonNode?> GetMixAsync(string application, string select, string? where, string? group)
        {
            var startTime = await GetTestStartTimeAsync(application);
            var endTime = await GetTestEndTimeAsync(application);
            if (select.Contains("{totalSeconds}"))
            {
                double totalSeconds = GetTotalSeconds(application, startTime, endTime);
                select = select.Replace("{totalSeconds}", totalSeconds.ToString());
            }

            string endTimeCondition = string.IsNullOrEmpty(endTime)
                ? "now()"
                : $"'{endTime}'";
            string groupCondition = string.IsNullOrEmpty(group) ? "" : $"group by  {group}";

            string influxQL = $@"
                SELECT 
	                {select} 
                FROM jmeter 
                WHERE 1=1
                    AND time >= '{startTime}' 
                    AND time <= {endTimeCondition}  
                    AND application = '{application}'  
                    {where}
                {groupCondition}
                tz('{TIMEZONE}');
            ";
            _logger.Information($"influxQL: {influxQL}");
            return await QueryInfluxQLAsync(influxQL);
        }
        #endregion

        #region 数据解析
        //AGG 将 all 行中的 min max avg 和 median 字段替换为所有非 all 行中的全局最小值和最大值
        private static JsonNode? UpdateAllRowMinMax(JsonNode jsonNode)
        {
            var jsonString = jsonNode.ToJsonString();
            JsonNode? modifiedNode = JsonNode.Parse(jsonString);
            JsonArray? series = modifiedNode?["results"]?[0]?["series"]?.AsArray();
            if (series == null) return modifiedNode;

            double? minFromNonAll = null;
            double? maxFromNonAll = null;

            // 新增：收集所有非 all 的 avg 值
            List<double> avgValues = [];

            // 遍历找出非 all 数据中的 min 最小值和 max 最大值，同时收集 avg 值
            foreach (var seriesItem in series)
            {
                string? transaction = seriesItem?["tags"]?["transaction"]?.GetValue<string>();
                if (seriesItem == null || transaction == null) continue;

                if (transaction != "all")
                {
                    JsonArray? values = seriesItem?["values"]?.AsArray();
                    if (values == null) continue;

                    foreach (JsonArray valueArray in values.Cast<JsonArray>())
                    {
                        if (valueArray == null) continue;

                        // min 在索引 7，max 在索引 6，avg 在索引 3
                        if (valueArray.Count > 7)
                        {
                            // 获取 min
                            JsonNode? minNode = valueArray[7];
                            if (minNode != null && minNode.GetValueKind() != System.Text.Json.JsonValueKind.Null)
                            {
                                double currentMin = minNode.GetValue<double>();
                                if (!minFromNonAll.HasValue || currentMin < minFromNonAll.Value)
                                {
                                    minFromNonAll = currentMin;
                                }
                            }

                            // 获取 max
                            JsonNode? maxNode = valueArray[6];
                            if (maxNode != null && maxNode.GetValueKind() != System.Text.Json.JsonValueKind.Null)
                            {
                                double currentMax = maxNode.GetValue<double>();
                                if (!maxFromNonAll.HasValue || currentMax > maxFromNonAll.Value)
                                {
                                    maxFromNonAll = currentMax;
                                }
                            }

                            // 新增：收集 avg 值（索引 3）
                            JsonNode? avgNode = valueArray[3];
                            if (avgNode != null && avgNode.GetValueKind() != System.Text.Json.JsonValueKind.Null)
                            {
                                double avgValue = avgNode.GetValue<double>();
                                avgValues.Add(avgValue);
                            }
                        }
                    }
                }
            }

            // 新增：计算 avg 的均值和中间值（中位数）
            double avgMean = 0;
            double avgMedian = 0;

            if (avgValues.Count > 0)
            {
                // 均值
                avgMean = avgValues.Average();

                // 中位数
                avgValues.Sort();
                int count = avgValues.Count;
                if (count % 2 == 0)
                {
                    // 偶数个，取中间两个的平均值
                    avgMedian = (avgValues[count / 2 - 1] + avgValues[count / 2]) / 2;
                }
                else
                {
                    // 奇数个，取中间那个
                    avgMedian = avgValues[count / 2];
                }
            }

            // 替换 all 数据中的 min 和 max，以及新增的 avg 均值和中间值
            foreach (var seriesItem in series)
            {
                string? transaction = seriesItem?["tags"]?["transaction"]?.GetValue<string>();

                if (transaction == "all")
                {
                    JsonArray? values = seriesItem?["values"]?.AsArray();
                    if (values != null)
                    {
                        foreach (JsonArray valueArray in values.Cast<JsonArray>())
                        {
                            if (valueArray.Count > 7)
                            {
                                if (minFromNonAll.HasValue)
                                {
                                    valueArray[7] = JsonValue.Create(minFromNonAll.Value);
                                }

                                if (maxFromNonAll.HasValue)
                                {
                                    valueArray[6] = JsonValue.Create(maxFromNonAll.Value);
                                }

                                // 新增：将 avg 的均值和中间值也存储到 all 行中
                                // 可以选择存储到额外的字段，或者覆盖原有的 avg 和新增字段
                                // 方案1：覆盖原有的 avg（索引3）为均值
                                if (valueArray.Count > 4)
                                {
                                    valueArray[3] = JsonValue.Create(Math.Round(avgMean, 2));
                                    valueArray[4] = JsonValue.Create(Math.Round(avgMedian, 2));
                                }
                            }
                        }
                    }
                }
            }

            // 可选：通过日志输出统计结果
            _logger.Information($"非 all 事务数量: {avgValues.Count}");
            _logger.Information($"Avg 均值: {avgMean:F2}");
            _logger.Information($"Avg 中位数: {avgMedian:F2}");
            _logger.Information($"Min 最小值: {minFromNonAll}");
            _logger.Information($"Max 最大值: {maxFromNonAll}");

            return modifiedNode;
        }
        //AGG 将统计字段（avg、median、pct90、pct95、pct99、rb、sb）的值向下取整，去除小数部分
        private static JsonNode? RemoveDecimalsFromStats(JsonNode jsonNode)
        {
            var jsonString = jsonNode.ToJsonString();
            JsonNode? modifiedNode = JsonNode.Parse(jsonString);
            JsonArray? series = modifiedNode?["results"]?[0]?["series"]?.AsArray();
            if (series == null) return modifiedNode;

            // 字段索引映射（根据实际 JSON 结构调整）
            // 假设 values 数组结构：[time, avg, median, pct90, pct95, pct99, max, min, rb, sb, ...]
            // 索引：      0    1     2      3      4      5      6    7
            int avgIndex = 3;
            int medianIndex = 4;
            int pct90Index = 8;
            int pct95Index = 9;
            int pct99Index = 10;
            int rbIndex = 11;
            int sbIndex = 12;
            int tpsIndex = 13;


            // 遍历找出非 all 数据中的 min 最小值和 max 最大值
            foreach (var seriesItem in series)
            {
                string? transaction = seriesItem?["tags"]?["transaction"]?.GetValue<string>();
                if (seriesItem == null || transaction == null) continue;

                JsonArray? values = seriesItem?["values"]?.AsArray();
                if (values == null) continue;

                foreach (JsonArray valueArray in values.Cast<JsonArray>())
                {
                    if (valueArray == null) continue;

                    // 处理所有行的 avg, median, pct90, pct95, pct99（去掉小数）
                    // avg
                    if (valueArray.Count > avgIndex)
                    {
                        JsonNode? avgNode = valueArray[avgIndex];
                        if (avgNode != null && avgNode.GetValueKind() != System.Text.Json.JsonValueKind.Null)
                        {
                            double avgValue = avgNode.GetValue<double>();
                            valueArray[avgIndex] = JsonValue.Create(Math.Round(avgValue, MidpointRounding.AwayFromZero));


                        }
                    }

                    // median
                    if (valueArray.Count > medianIndex)
                    {
                        JsonNode? medianNode = valueArray[medianIndex];
                        if (medianNode != null && medianNode.GetValueKind() != System.Text.Json.JsonValueKind.Null)
                        {
                            double medianValue = medianNode.GetValue<double>();
                            valueArray[medianIndex] = JsonValue.Create(Math.Round(medianValue, MidpointRounding.AwayFromZero));
                        }
                    }

                    // pct90
                    if (valueArray.Count > pct90Index)
                    {
                        JsonNode? pct90Node = valueArray[pct90Index];
                        if (pct90Node != null && pct90Node.GetValueKind() != System.Text.Json.JsonValueKind.Null)
                        {
                            double pct90Value = pct90Node.GetValue<double>();
                            valueArray[pct90Index] = JsonValue.Create(Math.Round(pct90Value, MidpointRounding.AwayFromZero));
                        }
                    }

                    // pct95
                    if (valueArray.Count > pct95Index)
                    {
                        JsonNode? pct95Node = valueArray[pct95Index];
                        if (pct95Node != null && pct95Node.GetValueKind() != System.Text.Json.JsonValueKind.Null)
                        {
                            double pct95Value = pct95Node.GetValue<double>();
                            valueArray[pct95Index] = JsonValue.Create(Math.Round(pct95Value, MidpointRounding.AwayFromZero));
                        }
                    }

                    // pct99
                    if (valueArray.Count > pct99Index)
                    {
                        JsonNode? pct99Node = valueArray[pct99Index];
                        if (pct99Node != null && pct99Node.GetValueKind() != System.Text.Json.JsonValueKind.Null)
                        {
                            double pct99Value = pct99Node.GetValue<double>();
                            valueArray[pct99Index] = JsonValue.Create(Math.Round(pct99Value, MidpointRounding.AwayFromZero));
                        }
                    }

                    // rb
                    if (valueArray.Count > rbIndex)
                    {
                        JsonNode? rbNode = valueArray[rbIndex];
                        if (rbNode != null && rbNode.GetValueKind() != System.Text.Json.JsonValueKind.Null)
                        {
                            double rbValue = rbNode.GetValue<double>();
                            valueArray[rbIndex] = JsonValue.Create(Math.Round(rbValue, MidpointRounding.AwayFromZero));
                        }
                    }

                    // sb
                    if (valueArray.Count > sbIndex)
                    {
                        JsonNode? sbNode = valueArray[sbIndex];
                        if (sbNode != null && sbNode.GetValueKind() != System.Text.Json.JsonValueKind.Null)
                        {
                            double sbValue = sbNode.GetValue<double>();
                            valueArray[sbIndex] = JsonValue.Create(Math.Round(sbValue, MidpointRounding.AwayFromZero));
                        }
                    }

                    // tps
                    if (valueArray.Count > tpsIndex)
                    {
                        JsonNode? tpsNode = valueArray[tpsIndex];
                        if (tpsNode != null && tpsNode.GetValueKind() != System.Text.Json.JsonValueKind.Null)
                        {
                            double tpsValue = tpsNode.GetValue<double>();
                            valueArray[tpsIndex] = JsonValue.Create(Math.Round(tpsValue, MidpointRounding.AwayFromZero));
                        }
                    }
                }
            }


            return modifiedNode;
        }
        private static Dictionary<string, int>? ParseErrorToDic(JsonNode? jsonNode)
        {
            var resultDict = new Dictionary<string, int>();
            if (jsonNode == null) return null;

            var allErrCount = 0;
            // 遍历 results
            if (jsonNode["results"] is JsonArray results)
            {
                foreach (var result in results)
                {
                    // 获取 series 数组
                    if (result?["series"] is JsonArray series)
                    {
                        foreach (var item in series)
                        {
                            // 获取 transaction 值
                            string? transaction = item?["tags"]?["transaction"]?.GetValue<string>();

                            // 获取 values 数组中的 error（第二个元素）
                            if (item?["values"] is JsonArray values && values.Count > 0)
                            {
                                if (values[0] is JsonArray firstValue && firstValue.Count >= 2)
                                {
                                    int error = firstValue[1]?.GetValue<int>() ?? 0;
                                    if (!string.IsNullOrEmpty(transaction))
                                    {
                                        allErrCount += error;
                                        resultDict[transaction] = error;
                                    }
                                }
                            }
                        }
                    }
                }
            }
            resultDict["all"] = allErrCount;
            return resultDict;
        }
        //AGG 格式化
        public static List<InfluxAggData> ParseAgg(JsonNode? jsonNode, Dictionary<string, int>? errorDict)
        {
            var resultList = new List<InfluxAggData>();

            try
            {
                JsonArray? seriesArray = jsonNode?["results"]?[0]?["series"]?.AsArray();

                if (seriesArray == null) return resultList;

                foreach (JsonNode? seriesItem in seriesArray)
                {
                    if (seriesItem == null) continue;

                    // 获取 transaction 作为 Label
                    string label = seriesItem["tags"]?["transaction"]?.GetValue<string>() ?? "";

                    // 获取 values 数组
                    JsonArray? valuesArray = seriesItem["values"]?.AsArray();
                    if (valuesArray == null || valuesArray.Count == 0) continue;

                    // 取第一个 values 数据（假设每个 series 只有一条数据）
                    JsonNode? firstValue = valuesArray[0];

                    if (firstValue is JsonArray valueArr && valueArr.Count >= 14)
                    {
                        var data = new InfluxAggData
                        {
                            Label = label == "all" ? "TOTAL" : label,
                            Samples = valueArr[1]?.GetValue<int>() ?? 0,           // sample
                            Average = valueArr[3]?.GetValue<double>() ?? 0,           // avg
                            Median = valueArr[4]?.GetValue<double>() ?? 0,            // median
                            Maximum = valueArr[6]?.GetValue<double>() ?? 0,           // max
                            Min = valueArr[7]?.GetValue<double>() ?? 0,               // min
                            Percent90Line = valueArr[8]?.GetValue<double>() ?? 0,     // pct90
                            Percent95Line = valueArr[9]?.GetValue<double>() ?? 0,     // pct95
                            Percent99Line = valueArr[10]?.GetValue<double>() ?? 0,    // pct99
                            ReceivedKBPerSec = valueArr[11]?.GetValue<double>() ?? 0, // rb
                            SentKBPerSec = valueArr[12]?.GetValue<double>() ?? 0,     // sb
                            Throughput = valueArr[13]?.GetValue<double>() ?? 0,       // tps

                        };

                        var errCount = 0;
                        // 从 errorDict 中获取对应 transaction 的错误数，如果没有则默认为 0
                        errorDict?.TryGetValue(label, out errCount);

                        // 计算错误率
                        int samples = data.Samples;
                        if (samples > 0)
                        {
                            double errorRate = (double)errCount / samples * 100;
                            data.ErrorPercent = $"{errorRate:F2}%";
                        }
                        else
                        {
                            data.ErrorPercent = "0.00%";
                        }

                        resultList.Add(data);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.Warning($"转换失败: {ex.Message}");
            }

            return resultList;
        }
        //TPS 总TPS
        public static JsonObject ParseSumTps(JsonNode? jsonNode)
        {
            var result = new JsonObject();

            try
            {
                var series = jsonNode?["results"]?[0]?["series"]?[0];

                if (series == null) return result;

                // 获取列名
                var columns = series["columns"]?.AsArray();
                // 获取数据值
                var values = series["values"]?.AsArray();

                if (columns == null || values == null) return result;

                // 找到时间列和其他数据列的索引
                int timeIndex = -1;
                var dataIndices = new Dictionary<string, int>();

                for (int i = 0; i < columns.Count; i++)
                {
                    string? colName = columns[i]?.GetValue<string>();
                    if (colName == "time")
                    {
                        timeIndex = i;
                    }
                    else if (colName != null)
                    {
                        dataIndices[colName] = i;
                    }
                }

                // 为每个数据列创建数组
                foreach (var kvp in dataIndices)
                {
                    result[kvp.Key] = new JsonArray();
                }

                // 遍历数据行
                foreach (JsonNode? valueItem in values)
                {
                    if (valueItem is JsonArray valueArr && timeIndex >= 0)
                    {
                        string? timeValue = valueArr[timeIndex]?.GetValue<string>();

                        // 为每个数据列添加 [时间, 值] 对
                        foreach (var kvp in dataIndices)
                        {
                            if (result[kvp.Key] is JsonArray targetArray && valueArr.Count > kvp.Value)
                            {
                                double dataValue = valueArr[kvp.Value]?.GetValue<double>() ?? 0;
                                double roundedSum = Math.Round(dataValue, 2);
                                var timeValuePair = new JsonArray { timeValue, roundedSum };
                                targetArray.Add(timeValuePair);
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.Warning($"转换失败: {ex.Message}");
            }

            return result;
        }
        //TPS 子TPS
        public static JsonObject ParseSubTps(JsonNode? jsonNode)
        {
            var result = new JsonObject();

            try
            {
                JsonArray? seriesArray = jsonNode?["results"]?[0]?["series"]?.AsArray();

                if (seriesArray == null) return result;

                foreach (JsonNode? seriesItem in seriesArray)
                {
                    if (seriesItem == null) continue;

                    // 获取 tags
                    string transaction = seriesItem["tags"]?["transaction"]?.GetValue<string>() ?? "";
                    string statut = seriesItem["tags"]?["statut"]?.GetValue<string>() ?? "";

                    // 构建 key
                    string statusText = statut == "ok" ? "success" : "failure";
                    string key = $"{transaction}-{statusText}";

                    // 获取 values 数组
                    JsonArray? valuesArray = seriesItem["values"]?.AsArray();
                    if (valuesArray == null) continue;

                    // 转换 values 数组（时间转为 UTC）
                    var convertedValues = new JsonArray();
                    foreach (JsonNode? valueItem in valuesArray)
                    {
                        if (valueItem is JsonArray valueArr && valueArr.Count >= 2)
                        {
                            // 转换时间为 UTC
                            string? originalTime = valueArr[0]?.GetValue<string>();
                            double sum = valueArr[1]?.GetValue<double>() ?? 0;
                            // 保留2位小数
                            double roundedSum = Math.Round(sum, 2);

                            var timeValuePair = new JsonArray { originalTime, roundedSum };
                            convertedValues.Add(timeValuePair);
                        }
                    }

                    result[key] = convertedValues;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"转换失败: {ex.Message}");
            }

            return result;
        }
        //不在接口名上增加success或failure后缀，直接显示statut的值（ok或ko）
        public static JsonObject ParseSubTps2(JsonNode? jsonNode)
        {
            var result = new JsonObject();

            try
            {
                JsonArray? seriesArray = jsonNode?["results"]?[0]?["series"]?.AsArray();

                if (seriesArray == null) return result;

                foreach (JsonNode? seriesItem in seriesArray)
                {
                    if (seriesItem == null) continue;

                    // 获取 tags
                    string transaction = seriesItem["tags"]?["transaction"]?.GetValue<string>() ?? "";
                    string statut = seriesItem["tags"]?["statut"]?.GetValue<string>() ?? "";

                    // 构建 key
                    string key = $"{transaction}";

                    // 获取 values 数组
                    JsonArray? valuesArray = seriesItem["values"]?.AsArray();
                    if (valuesArray == null) continue;

                    // 转换 values 数组（时间转为 UTC）
                    var convertedValues = new JsonArray();
                    foreach (JsonNode? valueItem in valuesArray)
                    {
                        if (valueItem is JsonArray valueArr && valueArr.Count >= 2)
                        {
                            // 转换时间为 UTC
                            string? originalTime = valueArr[0]?.GetValue<string>();
                            double sum = valueArr[1]?.GetValue<double>() ?? 0;
                            // 保留2位小数
                            double roundedSum = Math.Round(sum, 2);

                            var timeValuePair = new JsonArray { originalTime, roundedSum };
                            convertedValues.Add(timeValuePair);
                        }
                    }

                    result[key] = convertedValues;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"转换失败: {ex.Message}");
            }

            return result;
        }
        //Single 解析曲线图
        public static JsonObject ParseSingleLine(JsonNode? jsonNode)
        {
            var result = new JsonObject();
            var dataArray = new JsonArray();

            try
            {
                var series = jsonNode?["results"]?[0]?["series"]?[0];
                if (series == null) return result;

                var values = series["values"]?.AsArray();
                if (values == null) return result;

                foreach (JsonNode? valueItem in values)
                {
                    if (valueItem is JsonArray valueArr && valueArr.Count >= 2)
                    {
                        // 获取原始时间（带时区）
                        string? originalTime = valueArr[0]?.GetValue<string>();
                        // 转换为 UTC Z 格式
                        // 获取数值
                        double sum = valueArr[1]?.GetValue<double>() ?? 0;

                        // 保留2位小数
                        double roundedSum = Math.Round(sum, 2);
                        // 添加到数组
                        var timeValuePair = new JsonArray { originalTime, roundedSum };
                        dataArray.Add(timeValuePair);
                    }
                }

                result["all"] = dataArray;
            }
            catch (Exception ex)
            {
                _logger.Warning($"转换失败: {ex.Message}");
            }

            return result;
        }
        //ERROR 解析错误详情
        private static List<InfluxErrorCountDetails> ParseErrorCountList(JsonNode? rootNode)
        {
            //var resultCountList = new List<InfluxErrorCount>();
            var resultCountDetails = new List<InfluxErrorCountDetails>();
            try
            {
                // 安全获取 series 数组
                JsonArray? seriesArray = rootNode?["results"]?[0]?["series"]?.AsArray();
                if (seriesArray == null) return resultCountDetails;

                foreach (JsonNode? seriesItem in seriesArray)
                {
                    if (seriesItem == null) continue;

                    // 直接从 seriesItem 获取 tags
                    string transaction = seriesItem["tags"]?["transaction"]?.GetValue<string>() ?? "";
                    int sum = seriesItem["values"]?[0]?[1]?.GetValue<int>() ?? 0;

                    // 直接从 seriesItem 获取 values
                    JsonArray? valuesArray = seriesItem["values"]?.AsArray();
                    if (valuesArray == null) continue;

                    foreach (JsonNode? valueItem in valuesArray)
                    {
                        if (valueItem is JsonArray valueArr && valueArr.Count >= 2)
                        {
                            int fileCount = valueArr[1]?.GetValue<int>() ?? 0;
                            resultCountDetails.Add(new InfluxErrorCountDetails
                            {
                                Transaction = transaction,
                                Sum = sum,
                            });
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.Warning($"解析失败: {ex.Message}");
            }
            return resultCountDetails;
        }
        private static List<InfluxErrorTransaction> ParseErrorTransactionList(JsonNode? rootNode)
        {
            var resultTransactionList = new List<InfluxErrorTransaction>();

            try
            {
                var transactionDict = new Dictionary<string, InfluxErrorTransaction>();

                JsonArray? seriesArray = rootNode?["results"]?[0]?["series"]?.AsArray();
                if (seriesArray == null) return resultTransactionList;

                foreach (JsonNode? seriesItem in seriesArray)
                {
                    if (seriesItem == null) continue;

                    string transaction = seriesItem["tags"]?["transaction"]?.GetValue<string>() ?? "";
                    if (string.IsNullOrEmpty(transaction)) continue;

                    string responseCode = seriesItem["tags"]?["responseCode"]?.GetValue<string>() ?? "";
                    string responseMessage = seriesItem["tags"]?["responseMessage"]?.GetValue<string>() ?? "";

                    JsonArray? valuesArray = seriesItem["values"]?.AsArray();
                    if (valuesArray == null) continue;

                    int totalCount = 0;
                    foreach (JsonNode? valueItem in valuesArray)
                    {
                        if (valueItem is JsonArray valueArr && valueArr.Count >= 2)
                        {
                            int fileCount = valueArr[1]?.GetValue<int>() ?? 0;
                            totalCount += fileCount;
                        }
                    }

                    if (transactionDict.TryGetValue(transaction, out InfluxErrorTransaction? existingItem))
                    {
                        var existingDetail = existingItem.Count.FirstOrDefault(d => d.ResponseCode == responseCode);

                        if (existingDetail != null)
                        {
                            // 相同错误码，累加 Count
                            existingDetail.Count += totalCount;
                        }
                        else
                        {
                            // 不同错误码，添加新详情
                            existingItem.Count.Add(new InfluxErrorTransactionDetails
                            {
                                Count = totalCount,
                                ResponseCode = responseCode,
                                ResponseMessage = responseMessage,
                            });
                        }
                    }
                    else
                    {
                        // 不存在，创建新对象
                        var newItem = new InfluxErrorTransaction
                        {
                            Transaction = transaction,
                            Count =
                            [
                                new() {
                                    Count = totalCount,
                                    ResponseCode = responseCode,
                                    ResponseMessage = responseMessage,
                                }
                            ]
                        };
                        transactionDict[transaction] = newItem;
                    }
                }

                resultTransactionList = [.. transactionDict.Values];
            }
            catch (Exception ex)
            {
                _logger.Warning($"解析失败: {ex.Message}");
            }

            return resultTransactionList;
        }
        #endregion

        #region 实体类
        public class InfluxErrorInfo
        {
            [JsonPropertyName("count")]
            public List<InfluxErrorCountDetails> Count { get; set; } = [];
            [JsonPropertyName("transaction")]
            public List<InfluxErrorTransaction> Transaction { get; set; } = [];
        }
        public class InfluxErrorCountDetails
        {
            [JsonPropertyName("transaction")]
            public string Transaction { get; set; } = "";
            [JsonPropertyName("sum")]
            public int Sum { get; set; }
        }
        public class InfluxErrorTransaction
        {
            [JsonPropertyName("transaction")]
            public string Transaction { get; set; } = "";
            [JsonPropertyName("count")]
            public List<InfluxErrorTransactionDetails> Count { get; set; } = [];
        }
        public class InfluxErrorTransactionDetails
        {
            [JsonPropertyName("count")]
            public int Count { get; set; }
            [JsonPropertyName("responseCode")]
            public string ResponseCode { get; set; } = "";
            [JsonPropertyName("responseMessage")]
            public string ResponseMessage { get; set; } = "";

        }
        public class InfluxCountData
        {
            [JsonPropertyName("count")]
            public Dictionary<string, double> Count { get; set; } = [];
            [JsonPropertyName("countError")]
            public Dictionary<string, double> CountError { get; set; } = [];
        }
        public class InfluxAggData
        {
            [JsonPropertyName("Label")]
            public string Label { get; set; } = "";
            [JsonPropertyName("# Samples")]
            public int Samples { get; set; }
            [JsonPropertyName("Average")]
            public double Average { get; set; }
            [JsonPropertyName("Median")]
            public double Median { get; set; }
            [JsonPropertyName("90% Line")]
            public double Percent90Line { get; set; }
            [JsonPropertyName("95% Line")]
            public double Percent95Line { get; set; }
            [JsonPropertyName("99% Line")]
            public double Percent99Line { get; set; }
            [JsonPropertyName("Min")]
            public double Min { get; set; }
            [JsonPropertyName("Maximum")]
            public double Maximum { get; set; }
            [JsonPropertyName("Error %")]
            public string ErrorPercent { get; set; } = "0.00%";
            [JsonPropertyName("Throughput")]
            public double Throughput { get; set; }
            [JsonPropertyName("Received KB/sec")]
            public double ReceivedKBPerSec { get; set; }
            [JsonPropertyName("Sent KB/sec")]
            public double SentKBPerSec { get; set; }
        }
        public class InfluxTimesData
        {
            [JsonPropertyName("start")]
            public string Start { get; set; } = "";
            [JsonPropertyName("granularity")]
            public int Granularity { get; set; }
            [JsonPropertyName("points")]
            public List<string> Points { get; set; } = [];
            [JsonPropertyName("end")]
            public string End { get; set; } = "";
            [JsonPropertyName("startTime")]
            public string StartTime { get; set; } = "";
            [JsonPropertyName("endTime")]
            public string EndTime { get; set; } = "";
        }
        #endregion


        // 根据总运行秒数计算轮次（每30秒一轮，返回5的倍数，最小值为5）
        public int CalculateInterval(int totalSeconds)
        {
            const int baseInterval = 30;
            int intervalSeconds = totalSeconds / baseInterval;  // 向下取整

            // 确保最小值为5
            if (intervalSeconds < 5)
                intervalSeconds = 5;
            else
                intervalSeconds = (intervalSeconds / 5) * 5;  // 向下取整到5的倍数

            return intervalSeconds;
        }

        public void Dispose()
        {
            _client?.Dispose();
        }
    }
}
