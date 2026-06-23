using DocumentFormat.OpenXml.EMMA;
using Google.Protobuf;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Serilog;
using SPBody.Services;
using System.Collections.Concurrent;
using System.Net;
using ILogger = Serilog.ILogger;
using System.Text.Json;
using JsonSerializer = System.Text.Json.JsonSerializer;
namespace SPBody.Helpers
{
    public class PrometheusAPI
    {
        private readonly HttpRequestService _httpRequestService;
        private readonly TestServerAPI _testServerAPI;
        private static readonly ILogger _logger = Log.ForContext<PrometheusAPI>();
        private readonly string _grafanaIp;
        private readonly string _grafanaPort;
        private readonly string _username;
        private readonly string _password;

        // 常量定义
        private static class Constants
        {
            public const int StatusSuccess = 0;
            public const int StatusNoDataSource = 1;
            public const int StatusBodyBuildFailed = 2;

            public const int DefaultSkipTimes = 4;
            public const int NetCardGigabit = 1000;
            public const int NetCardTenGigabit = 10000;

            public static readonly string[] LinuxPorts = ["9110", "9100"];
            public static readonly string[] WindowsPorts = ["9182"];
        }

        public PrometheusAPI(HttpRequestService httpRequestService, TestServerAPI testServerAPI)
        {
            _httpRequestService = httpRequestService;
            _testServerAPI = testServerAPI;
            var (Ip, Port, Username, Password) = ConfigInfo.GetGrafanaConfig();
            _grafanaIp = Ip;
            _grafanaPort = Port;
            _username = Username;
            _password = Password;
        }

        #region 公共方法

        /// <summary>
        /// 获取 Prometheus 监控数据
        /// </summary>
        public async Task<string> GetPromDataAsync(string monitorIp, string startTime, string endTime)
        {

            var os = ConfigInfo.LocalOs(monitorIp);
            var uid = ConfigInfo.LocalUid(monitorIp);

            if (string.IsNullOrEmpty(os) || string.IsNullOrEmpty(uid))
            {
                await MatchValidUidAsync(monitorIp);
                os = ConfigInfo.LocalOs(monitorIp);
                uid = ConfigInfo.LocalUid(monitorIp);

                if (string.IsNullOrEmpty(os) || string.IsNullOrEmpty(uid))
                {
                    _logger.Warning("所有数据源未匹配到有效数据 for IP {MonitorIp}", monitorIp);
                    return string.Empty;
                }
            }

            string body = await BuildQueryBodyAsync(monitorIp, os, uid, startTime, endTime);
            _logger.Information("Generated request body for IP {MonitorIp}", monitorIp);

            if (string.IsNullOrWhiteSpace(body))
            {
                _logger.Warning("构建的请求体为空 for IP {MonitorIp}", monitorIp);
                return string.Empty;
            }

            string response = await QueryPromDataAsync(body, _grafanaIp, _grafanaPort);
            return response;
        }
        public async Task<Prom?> GetArchiverPromDataAsync(string taskid, string ip, string startTime, string endTime)
        {
            var promResponse = await GetPromDataAsync(ip, startTime, endTime);
            if (promResponse == null)
            {
                _logger.Warning("获取普米响应数据失败 for IP {Ip}", ip);
                return null;
            }
            var parseResponse = JsonHelper.ParseArchiverPromData(promResponse);
            if (parseResponse == null)
            {
                _logger.Warning("解析普米响应数据失败 for IP {Ip}", ip);
                return null;
            }

            string data = JsonHelper.SerializeToJson(parseResponse);  
             
            if (string.IsNullOrWhiteSpace(data))
            {
                _logger.Warning("序列化普米数据失败 for IP {Ip}", ip);
                return null;
            }
            return new Prom()
            {
                Taskid = taskid,
                Ip = ip,
                Data = data
            };
        }

        public async Task<List<PromStatusResponse>?> GetPromStatusAsync(string[] ipArr, string startTime, string endTime)
        {
            List<PromStatusResponse> parseResponseList = [];
            foreach (var ip in ipArr)
            {
                var promResponse = await GetPromDataAsync(ip, startTime, endTime);
                if (promResponse == null)
                {
                    _logger.Warning("获取普米响应数据失败 for IP {Ip}", ip);
                    return null;
                }
                var parseResponse = JsonHelper.ParseArchiverPromDataAvg(ip, promResponse);

                if (parseResponse == null)
                {
                    _logger.Warning("解析普米响应数据失败 for IP {Ip}", ip);
                    return null;
                }
                parseResponseList.Add(parseResponse);
            }
            return parseResponseList;
        }

        #endregion

        #region 请求体构建

        /// <summary>
        /// 构建查询请求体
        /// </summary>
        public async Task<string> BuildQueryBodyAsync(string ip, string os, string uid, string startTime, string endTime)
        {
            var sqlBuilder = new SqlQueryBuilder(ip, uid);
            var queries = os switch
            {
                "Linux" => sqlBuilder.BuildLinuxQueries(),
                "Windows" => sqlBuilder.BuildWindowsQueries(),
                _ => throw new ArgumentException($"Unsupported OS type: {os}")
            };

            return BuildQueryRequestBody(queries, startTime, endTime);
        }

        private static string BuildQueryRequestBody(Dictionary<string, string> queries, string startTime, string endTime)
        {
            var queriesArray = string.Join(",", queries.Values);
            return $$"""
            {
                "queries": [{{queriesArray}}],
                "from": "{{startTime}}",
                "to": "{{endTime}}"
            }
            """;
        }
        #endregion

        #region SQL 构建器

        private class SqlQueryBuilder(string ip, string uid)
        {
            private readonly string _ip = ip;
            private readonly string _uid = uid;

            public Dictionary<string, string> BuildLinuxQueries()
            {
                return new Dictionary<string, string>
                {
                    ["usedCPU"] = BuildQueryObject(
                        $"100 - avg(irate(node_cpu_seconds_total{{instance=~'{_ip}:91.*',mode='idle'}}[1m])) by(instance) *100",
                        "usedCPU"),
                    ["usedMEM"] = BuildQueryObject(
                        $"avg((1 - ((node_memory_Cached_bytes{{instance=~'{_ip}:91.*'}} + node_memory_Buffers_bytes{{instance=~'{_ip}:91.*'}} + node_memory_MemFree_bytes{{instance=~'{_ip}:91.*'}}) / (node_memory_MemTotal_bytes{{instance=~'{_ip}:91.*'}}))) *100) by(instance)",
                        "usedMEM"),
                    ["usedNETr"] = BuildQueryObject(
                        $"sum(irate(node_network_receive_bytes_total{{device != 'lo', instance=~'{_ip}:91.*'}}[1m])*8) by(instance)",
                        "usedNETr"),
                    ["usedNETw"] = BuildQueryObject(
                        $"sum(irate(node_network_transmit_bytes_total{{device != 'lo', instance=~'{_ip}:91.*'}}[1m])*8) by(instance)",
                        "usedNETw"),
                    ["usedDISKr"] = BuildQueryObject(
                        $"avg(irate(node_disk_read_bytes_total{{instance=~'{_ip}:91.*',device =~ 'sd.*|vd.*'}}[1m])) by(instance)",
                        "usedDISKr"),
                    ["usedDISKw"] = BuildQueryObject(
                        $"avg(irate(node_disk_written_bytes_total{{instance=~'{_ip}:91.*',device =~ 'sd.*|vd.*'}}[1m])) by(instance)",
                        "usedDISKw"),
                    ["netCardType"] = BuildQueryObject(
                        $"node_network_info{{instance=~'{_ip}:91.*',device=~'p1p1|p1p2'}}",
                        "netCardType")
                };
            }

            public Dictionary<string, string> BuildWindowsQueries()
            {
                return new Dictionary<string, string>
                {
                    ["usedCPU"] = BuildQueryObject(
                        $"100 - avg(irate(windows_cpu_time_total{{instance=~'{_ip}:91.*',mode='idle'}}[1m])) by(instance) *100",
                        "usedCPU"),
                    ["usedMEM"] = BuildQueryObject(
                        $"avg(100.0 - 100 * windows_os_physical_memory_free_bytes{{instance=~'{_ip}:91.*'}} / windows_cs_physical_memory_bytes{{instance=~'{_ip}:91.*'}}) by(instance)",
                        "usedMEM"),
                    ["usedNETr"] = BuildQueryObject(
                        $"sum(irate(windows_net_bytes_received_total{{instance=~'{_ip}:91.*',nic!~'isatap.*|VPN.*'}}[1m])) by(instance) *8",
                        "usedNETr"),
                    ["usedNETw"] = BuildQueryObject(
                        $"sum(irate(windows_net_bytes_sent_total{{instance=~'{_ip}:91.*',nic!~'isatap.*|VPN.*'}}[1m])) by(instance) *8",
                        "usedNETw"),
                    ["usedDISKr"] = BuildQueryObject(
                        $"avg(irate(windows_logical_disk_read_bytes_total{{instance=~'{_ip}:91.*'}}[1m])) by(instance)",
                        "usedDISKr"),
                    ["usedDISKw"] = BuildQueryObject(
                        $"avg(irate(windows_logical_disk_write_bytes_total{{instance=~'{_ip}:91.*'}}[1m])) by(instance)",
                        "usedDISKw"),
                    ["netCardType"] = BuildQueryObject(
                        $"windows_net_bytes_received_total{{instance=~'{_ip}:91.*', nic=~'.*X520.*|.*X550.*'}}",
                        "netCardType")
                };
            }

            private string BuildQueryObject(string sql, string key)
            {
                return $$"""
                {
                    "expr": "{{sql}}",
                    "legendFormat": "{{key}}",
                    "datasource": {
                        "uid": "{{_uid}}",
                        "type": "prometheus"
                    },
                    "refId": "{{key}}",
                    "interval": "15",
                    "format": "time_series",
                    "queryType": "timeSeriesQuery",
                    "requestId": "",
                    "utcOffsetSec": 28800,
                    "datasourceId": "",
                    "intervalMs": 1000,
                    "maxDataPoints": 1402
                }
                """;
            }
        }

        #endregion

        #region HTTP 请求

        /// <summary>
        /// 查询 Prometheus 数据
        /// </summary>
        public async Task<string> QueryPromDataAsync(string body, string grafanaIp, string grafanaPort)
        {
            string grafanaUrl = $"http://{grafanaIp}:{grafanaPort}/api/ds/query";
            if (ConfigInfo.PromMockEnabled())
            {
                var mockPromResponse = "{\"results\":{\"netCardType\":{\"status\":200,\"frames\":[{\"schema\":{\"refId\":\"netCardType\",\"meta\":{\"typeVersion\":[0,0],\"custom\":{\"calculatedMinStep\":15000},\"executedQueryString\":\"Expr: windows_net_bytes_received_total{instance=~'localhost:91.*', nic=~'.*X520.*|.*X550.*'}\\nStep: 15s\"},\"fields\":[]},\"data\":{\"values\":[]}}]},\"usedCPU\":{\"status\":200,\"frames\":[{\"schema\":{\"refId\":\"usedCPU\",\"meta\":{\"type\":\"timeseries-multi\",\"typeVersion\":[0,1],\"custom\":{\"calculatedMinStep\":15000,\"resultType\":\"matrix\"},\"executedQueryString\":\"Expr: 100 - avg(irate(windows_cpu_time_total{instance=~'localhost:91.*',mode='idle'}[1m])) by(instance) *100\\nStep: 15s\"},\"fields\":[{\"name\":\"Time\",\"type\":\"time\",\"typeInfo\":{\"frame\":\"time.Time\"},\"config\":{\"interval\":15000}},{\"name\":\"Value\",\"type\":\"number\",\"typeInfo\":{\"frame\":\"float64\"},\"labels\":{\"instance\":\"localhost:9182\"},\"config\":{\"displayNameFromDS\":\"usedCPU\"}}]},\"data\":{\"values\":[[1775200800000,1775200815000,1775200830000,1775200845000,1775200860000,1775200875000,1775200890000,1775200905000,1775200920000,1775200935000,1775200950000,1775200965000,1775200980000,1775200995000,1775201010000,1775201025000,1775201040000,1775201055000,1775201070000,1775201085000,1775201100000],[15.026041666666671,14.973958333333343,18.0078125,20.87239583333333,14.453125,14.466145833333329,22.31770833333333,15.833333333333329,14.518229166666657,16.705729166666657,19.622395833333343,17.903645833333343,21.43229166666667,19.596354166666657,13.9453125,12.03125,12.486979166666671,12.473958333333329,35.02604166666666,43.59375,41.080729166666664]]}}]},\"usedDISKr\":{\"status\":200,\"frames\":[{\"schema\":{\"refId\":\"usedDISKr\",\"meta\":{\"type\":\"timeseries-multi\",\"typeVersion\":[0,1],\"custom\":{\"calculatedMinStep\":15000,\"resultType\":\"matrix\"},\"executedQueryString\":\"Expr: avg(irate(windows_logical_disk_read_bytes_total{instance=~'localhost:91.*'}[1m])) by(instance)\\nStep: 15s\"},\"fields\":[{\"name\":\"Time\",\"type\":\"time\",\"typeInfo\":{\"frame\":\"time.Time\"},\"config\":{\"interval\":15000}},{\"name\":\"Value\",\"type\":\"number\",\"typeInfo\":{\"frame\":\"float64\"},\"labels\":{\"instance\":\"localhost:9182\"},\"config\":{\"displayNameFromDS\":\"usedDISKr\"}}]},\"data\":{\"values\":[[1775200800000,1775200815000,1775200830000,1775200845000,1775200860000,1775200875000,1775200890000,1775200905000,1775200920000,1775200935000,1775200950000,1775200965000,1775200980000,1775200995000,1775201010000,1775201025000,1775201040000,1775201055000,1775201070000,1775201085000,1775201100000],[136.53333333333333,1092.2666666666667,15092.622222222222,180923.7333333333,1092.2666666666667,1001.2444444444444,266484.6222222222,14171.022222222222,910.2222222222222,2048,15007.28888888889,4596.622222222222,49015.46666666667,119586.13333333332,6587.733333333334,51746.13333333333,12276.622222222222,27272.533333333336,755837.1555555556,999344.3555555557,29872.355555555554]]}}]},\"usedDISKw\":{\"status\":200,\"frames\":[{\"schema\":{\"refId\":\"usedDISKw\",\"meta\":{\"type\":\"timeseries-multi\",\"typeVersion\":[0,1],\"custom\":{\"calculatedMinStep\":15000,\"resultType\":\"matrix\"},\"executedQueryString\":\"Expr: avg(irate(windows_logical_disk_write_bytes_total{instance=~'localhost:91.*'}[1m])) by(instance)\\nStep: 15s\"},\"fields\":[{\"name\":\"Time\",\"type\":\"time\",\"typeInfo\":{\"frame\":\"time.Time\"},\"config\":{\"interval\":15000}},{\"name\":\"Value\",\"type\":\"number\",\"typeInfo\":{\"frame\":\"float64\"},\"labels\":{\"instance\":\"localhost:9182\"},\"config\":{\"displayNameFromDS\":\"usedDISKw\"}}]},\"data\":{\"values\":[[1775200800000,1775200815000,1775200830000,1775200845000,1775200860000,1775200875000,1775200890000,1775200905000,1775200920000,1775200935000,1775200950000,1775200965000,1775200980000,1775200995000,1775201010000,1775201025000,1775201040000,1775201055000,1775201070000,1775201085000,1775201100000],[21617.777777777777,16566.044444444444,34224.35555555556,1120449.4222222224,17112.17777777778,19615.28888888889,29081.600000000002,30594.844444444447,15974.4,28945.066666666666,56581.688888888886,20935.111111111113,56160.711111111115,80696.88888888889,44930.84444444444,18523.022222222226,27079.11111111111,18978.133333333335,76777.24444444444,897752.1777777778,187960.88888888888]]}}]},\"usedMEM\":{\"status\":200,\"frames\":[{\"schema\":{\"refId\":\"usedMEM\",\"meta\":{\"typeVersion\":[0,0],\"custom\":{\"calculatedMinStep\":15000},\"executedQueryString\":\"Expr: avg(100.0 - 100 * windows_os_physical_memory_free_bytes{instance=~'localhost:91.*'} / windows_cs_physical_memory_bytes{instance=~'localhost:91.*'}) by(instance)\\nStep: 15s\"},\"fields\":[]},\"data\":{\"values\":[]}}]},\"usedNETr\":{\"status\":200,\"frames\":[{\"schema\":{\"refId\":\"usedNETr\",\"meta\":{\"type\":\"timeseries-multi\",\"typeVersion\":[0,1],\"custom\":{\"calculatedMinStep\":15000,\"resultType\":\"matrix\"},\"executedQueryString\":\"Expr: sum(irate(windows_net_bytes_received_total{instance=~'localhost:91.*',nic!~'isatap.*|VPN.*'}[1m])) by(instance) *8\\nStep: 15s\"},\"fields\":[{\"name\":\"Time\",\"type\":\"time\",\"typeInfo\":{\"frame\":\"time.Time\"},\"config\":{\"interval\":15000}},{\"name\":\"Value\",\"type\":\"number\",\"typeInfo\":{\"frame\":\"float64\"},\"labels\":{\"instance\":\"localhost:9182\"},\"config\":{\"displayNameFromDS\":\"usedNETr\"}}]},\"data\":{\"values\":[[1775200800000,1775200815000,1775200830000,1775200845000,1775200860000,1775200875000,1775200890000,1775200905000,1775200920000,1775200935000,1775200950000,1775200965000,1775200980000,1775200995000,1775201010000,1775201025000,1775201040000,1775201055000,1775201070000,1775201085000,1775201100000],[10209.066666666668,11205.866666666667,11106.133333333333,24905.066666666666,10326.933333333332,11289.6,19737.6,10962.133333333333,10482.666666666666,18620.8,180243.2,107960.53333333334,21611.733333333334,13069.866666666667,14689.066666666668,11817.066666666668,32381.333333333332,21922.666666666668,74724.26666666666,28316.8,85909.86666666667]]}}]},\"usedNETw\":{\"status\":200,\"frames\":[{\"schema\":{\"refId\":\"usedNETw\",\"meta\":{\"type\":\"timeseries-multi\",\"typeVersion\":[0,1],\"custom\":{\"calculatedMinStep\":15000,\"resultType\":\"matrix\"},\"executedQueryString\":\"Expr: sum(irate(windows_net_bytes_sent_total{instance=~'localhost:91.*',nic!~'isatap.*|VPN.*'}[1m])) by(instance) *8\\nStep: 15s\"},\"fields\":[{\"name\":\"Time\",\"type\":\"time\",\"typeInfo\":{\"frame\":\"time.Time\"},\"config\":{\"interval\":15000}},{\"name\":\"Value\",\"type\":\"number\",\"typeInfo\":{\"frame\":\"float64\"},\"labels\":{\"instance\":\"localhost:9182\"},\"config\":{\"displayNameFromDS\":\"usedNETw\"}}]},\"data\":{\"values\":[[1775200800000,1775200815000,1775200830000,1775200845000,1775200860000,1775200875000,1775200890000,1775200905000,1775200920000,1775200935000,1775200950000,1775200965000,1775200980000,1775200995000,1775201010000,1775201025000,1775201040000,1775201055000,1775201070000,1775201085000,1775201100000],[16329.066666666668,34406.4,18948.266666666666,41778.13333333333,17974.4,37425.066666666666,22208,36869.86666666667,18064.533333333333,40682.666666666664,49972.26666666667,62984,27020.266666666666,38302.933333333334,28089.6,39108.26666666667,37286.4,45859.73333333333,42688,79111.46666666666,null]]}}]}}} ";
                return mockPromResponse;
            }
            string cookie = await GetCookie();
            string response = await _httpRequestService.PromPostAsync(grafanaUrl, body, cookie);
            if (ConfigInfo.PromApiLogEnabled())
            {
                _logger.Information("请求 URL: {GrafanaUrl}", grafanaUrl);
                _logger.Information("请求 Body: {RequestBody}", body);
                _logger.Information("响应 Body: {ResponseBody}", response);
            }

            return response;
        }

        /// <summary>
        /// 查询 Prometheus 数据（使用实例变量）UIDs
        /// </summary>
        public async Task<string> QueryPromDataAsync(string body)
        {
            return await QueryPromDataAsync(body, _grafanaIp, _grafanaPort);
        }

        /// <summary>
        /// 获取 Cookie
        /// </summary>
        public async Task<string> GetCookie()
        {
            return await LoginAsync(_grafanaIp, _grafanaPort, _username, _password);
        }

        /// <summary>
        /// 登录 Grafana
        /// </summary>
        public async Task<string> LoginAsync(string grafanaIp, string port, string username, string password)
        {
            string url = $"http://{grafanaIp}:{port}/login";
            string body = $$"""
            {
                "user": "{{username}}",
                "password": "{{password}}"
            }
            """;
            var response = await _httpRequestService.PromPostAsync(url, body);
            if (ConfigInfo.PromApiLogEnabled())
            {
                _logger.Information("请求 URL: {url}", url);
                _logger.Information("请求 Body: {RequestBody}", body);
                _logger.Information("响应 Body: {ResponseBody}", response);
            }
            return response;
        }

        #endregion

        #region UID 匹配

        /// <summary>
        /// 匹配有效的 UID
        /// </summary>
        public async Task MatchValidUidAsync(string ip)
        {
            //await GetCookie();
            List<string> uidList = GetUidList();

            var (uid, os) = await FindValidUidWithTimeoutAsync(ip, uidList);

            if (!string.IsNullOrEmpty(uid))
            {
                ConfigInfo.SetUidOs(ip, uid, os);
                _logger.Information("IP: {Ip}, UID: {Uid}, OS: {Os} 已更新", ip, uid, os);
            }
        }

        private async Task<(string uid, string os)> FindValidUidWithTimeoutAsync(string ip, List<string> uidList)
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30)); // 30秒超时

            var result = new ConcurrentBag<(string uid, string os)>();
            var tasks = uidList.Select(uid => Task.Run(async () =>
            {
                if (cts.Token.IsCancellationRequested)
                    return;

                try
                {
                    var (uidResult, osResult, isValid) = await ValidateUidAsync(ip, uid);
                    if (isValid && !cts.Token.IsCancellationRequested)
                    {
                        result.Add((uidResult, osResult));
                        await cts.CancelAsync();
                    }
                }
                catch (Exception ex)
                {
                    _logger.Error(ex, "处理 uid: {Uid} 时发生错误", uid);
                }
            })).ToList();

            try
            {
                await Task.WhenAll(tasks);
            }
            catch (OperationCanceledException)
            {
                _logger.Information("找到有效 UID，取消其他任务");
            }

            return result.FirstOrDefault();
        }

        private async Task<(string uid, string os, bool isValid)> ValidateUidAsync(string ip, string uid)
        {
            try
            {
                string responseUidBody = await QueryUidAvailabilityAsync(ip, uid);
                if (responseUidBody.Contains(ip))
                {
                    string os = DetectOsType(responseUidBody);
                    if (!string.IsNullOrEmpty(os))
                    {
                        string responsePerfBody = await QueryPerfDataAsync(os, ip, uid);
                        bool isValidBody = ValidatePerfResponse(responsePerfBody);
                        if (isValidBody)
                        {
                            return (uid, os, true);
                        }
                    }
                }
                return (uid, string.Empty, false);
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "验证 uid: {Uid} 时发生错误", uid);
                return (uid, string.Empty, false);
            }
        }

        /// <summary>
        /// 查询 UID 可用性
        /// </summary>
        public async Task<string> QueryUidAvailabilityAsync(string ip, string uid)
        {
            long timeStamp = Tools.GetBeijingTimestamp();
            string queryBody = $$"""
            {
                "queries": [{
                    "expr": "up{instance=~'{{ip}}:.*'}",
                    "datasource": {
                        "uid": "{{uid}}",
                        "te": "prometheus"
                    },
                    "refId": "ipOsTypeCheck",
                    "instant": true
                }],
                "from": "{{timeStamp}}",
                "to": "{{timeStamp}}"
            }
            """;
            return await QueryPromDataAsync(queryBody);
        }

        /// <summary>
        /// 检测操作系统类型
        /// </summary>
        public static string DetectOsType(string body)
        {
            if (Constants.LinuxPorts.Any(port => body.Contains($":{port}")))
                return "Linux";

            if (Constants.WindowsPorts.Any(port => body.Contains($":{port}")))
                return "Windows";

            return string.Empty;
        }

        /// <summary>
        /// 查询性能数据
        /// </summary>
        public async Task<string> QueryPerfDataAsync(string os, string ip, string uid)
        {
            long currentTime = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            long startTime = currentTime - 300000; // 5分钟前

            string body = await BuildQueryBodyAsync(ip, os, uid, startTime.ToString(), "now");
            var response = await QueryPromDataAsync(body);
            return response;
        }

        #endregion

        #region 响应验证和解析

        /// <summary>
        /// 验证性能响应
        /// </summary>
        public static bool ValidatePerfResponse(string perfBody)
        {
            if (string.IsNullOrWhiteSpace(perfBody))
            {
                _logger.Warning("普米响应体为空");
                return false;
            }

            var jo = JsonHelper.TryParseToJObject(perfBody);
            if (jo == null)
            {
                _logger.Warning("普米响应体不是有效的 JSON 格式");
                return false;
            }

            try
            {
                var parsedData = ParseResponseToDictionary(jo);
                bool hasUsedCpu = parsedData.ContainsKey("usedCPU_data");
                return hasUsedCpu;
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "解析普米响应体时发生异常");
                return false;
            }
        }

        /// <summary>
        /// 解析响应为字典
        /// </summary>
        public static Dictionary<string, List<long>> ParseResponseToDictionary(JObject responseDataJson)
        {
            var pathMappings = GetPathMappings();
            var result = new Dictionary<string, List<long>>();

            foreach (var mapping in pathMappings)
            {
                var token = responseDataJson.SelectToken(mapping.Value);

                if (mapping.Key == "netCardType")
                {
                    result[mapping.Key] = ParseNetCardType(token);
                }
                else
                {
                    var values = ParseNumericValues(token);
                    if (values.Count > 0)
                    {
                        result[mapping.Key] = values;
                    }
                }
            }

            return result;
        }

        private static Dictionary<string, string> GetPathMappings() => new()
        {
            ["usedCPU_time"] = "$.results.usedCPU.frames[0].data.values.[0]",
            ["usedCPU_data"] = "$.results.usedCPU.frames[0].data.values.[1]",
            ["usedMEM_time"] = "$.results.usedMEM.frames[0].data.values.[0]",
            ["usedMEM_data"] = "$.results.usedMEM.frames[0].data.values.[1]",
            ["usedNETr_time"] = "$.results.usedNETr.frames[0].data.values.[0]",
            ["usedNETr_data"] = "$.results.usedNETr.frames[0].data.values.[1]",
            ["usedNETw_time"] = "$.results.usedNETw.frames[0].data.values.[0]",
            ["usedNETw_data"] = "$.results.usedNETw.frames[0].data.values.[1]",
            ["usedDISKr_time"] = "$.results.usedDISKr.frames[0].data.values.[0]",
            ["usedDISKr_data"] = "$.results.usedDISKr.frames[0].data.values.[1]",
            ["usedDISKw_time"] = "$.results.usedDISKw.frames[0].data.values.[0]",
            ["usedDISKw_data"] = "$.results.usedDISKw.frames[0].data.values.[1]",
            ["netCardType"] = "$.results.netCardType.frames[0]"
        };

        private static List<long> ParseNetCardType(JToken? token)
        {
            return [token == null ? Constants.NetCardGigabit : Constants.NetCardTenGigabit];
        }

        private static List<long> ParseNumericValues(JToken? token)
        {
            var result = new List<long>();

            if (token is JArray array)
            {
                foreach (var item in array)
                {
                    result.Add(ConvertToLong(item));
                }
            }
            else if (token != null)
            {
                result.Add(ConvertToLong(token));
            }

            return result;
        }

        private static long ConvertToLong(JToken token)
        {
            try
            {
                return token.Type switch
                {
                    JTokenType.Integer => Math.Max(0, token.Value<long>()),
                    JTokenType.Float => Math.Max(0, (long)token.Value<double>()),
                    JTokenType.String when double.TryParse(token.Value<string>(), out double d) => Math.Max(0, (long)d),
                    _ => 0
                };
            }
            catch
            {
                return 0;
            }
        }

        #endregion

        #region 辅助方法

        public static List<string> GetUidList()
        {
            var uidListStr = ConfigInfo.RangeUid();
            var uidList = uidListStr.Split(',').ToList();
            return uidList;
        }

        private static JObject CreateErrorResponse(int status, string message)
        {
            return new JObject
            {
                ["status"] = status,
                ["message"] = message
            };
        }

        private static JObject CreateSuccessResponse(string responseData)
        {
            var result = JObject.Parse(responseData);

            // 保存原有属性（排除 status 和 message）
            var existingProps = result.Properties()
                .Where(p => p.Name != "status" && p.Name != "message")
                .ToList();

            // 清空对象
            result.RemoveAll();

            // 添加前置属性
            result["status"] = Constants.StatusSuccess;
            result["message"] = "Success";

            // 添加原有属性
            foreach (var prop in existingProps)
            {
                result[prop.Name] = prop.Value;
            }

            return result;
        }

        #endregion

        #region 方法调用链
        /*
         [外部调用]
            │
            ▼
        GetPromDataAsync() [公共入口]                                                           //主入口，协调整个流程
            │
            ├──► ConfigInfo.LocalOs/LocalUid() [读取缓存]
            │
            ├──► [如果无缓存] MatchValidUidAsync()                                           //匹配有效的数据源 UID	
            │       ├──► GetCookie()
            │       ├──► GetUidList()
            │       └──► FindValidUidWithTimeoutAsync()                                     //并行查找有效 UID
            │               └──► ValidateUidAsync() [并行执行]
            │                       ├──► QueryUidAvailabilityAsync()
            │                       │       └──► QueryPromDataAsync()
            │                       ├──► DetectOsType()
            │                       └──► QueryPerfDataAsync()
            │                               ├──► BuildQueryBodyAsync()
            │                               └──► QueryPromDataAsync()
            │
            ├──► BuildQueryBodyAsync()                                                      //构建查询请求体
            │       ├──► SqlQueryBuilder.BuildLinuxQueries/BuildWindowsQueries()
            │       │       └──► BuildQueryObject()
            │       └──► BuildQueryRequestBody()
            │
            ├──► QueryPromDataAsync()                                                       //发送 HTTP 请求
            │       ├──► GetCookie()
            │       │       └──► LoginAsync()
            │       └──► _httpRequestService.PromPostAsync()
            │
            └──► CreateSuccessResponse()                                                    //包装成功响应
                    └──► JObject.Parse + 属性重排序
         */
        #endregion


        #region 获取柜台包速

        /// <summary>
        /// 获取柜台包速数据
        /// </summary>
        public async Task<string> GetCounterSpeedAsync(string nodeName, string startTime, string endTime)
        {
            try
            {
                string queryBody = BuildCounterQueryBody(nodeName, startTime, endTime);
                string responseStr = await QueryCounterDataAsync(queryBody);

                
                if (string.IsNullOrWhiteSpace(responseStr))
                {
                    _logger.Warning("柜台包速响应为空，计数器: {nodeName}", nodeName);
                    return string.Empty;
                }
                if (responseStr.Contains("Data source not found"))
                {
                    _logger.Warning("所有数据源未匹配到有效数据 for IP {nodeName}", nodeName);
                    return responseStr;
                }
                return responseStr;
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "获取柜台包速数据失败，节点名: {nodeName}", nodeName);
                return ex.Message;
            }
        }
        public async Task<Speed?> GetArchiverCounterSpeedAsync(string taskid, string node, string startTime, string endTime)
        {
            var counterResponse = await GetCounterSpeedAsync(node, startTime, endTime);
            if (counterResponse == null)
            {
                _logger.Warning("获取柜台包速响应数据失败 for node {Node}", node);
                return null;
            }
            var parseResponse = JsonHelper.ParseArchiverCounterData(counterResponse);
            if (parseResponse == null)
            {
                _logger.Warning("解析柜台包速响应数据失败 for node {Node}", node);
                return null;
            }
            string data = JsonHelper.SerializeToJson(parseResponse);

            if (string.IsNullOrWhiteSpace(data))
            {
                _logger.Warning("序列化柜台包速数据失败 for node {Node}", node);
                return null;
            }

            return new Speed()
            {
                Taskid = taskid,
                Node = node,
                Data = data
            };
       }

        public async Task<object?> GetArchiverCounterSpeedAsync(string node, string startTime, string endTime)
        {
            var counterResponse = await GetCounterSpeedAsync(node, startTime, endTime);
            if (counterResponse == null)
            {
                _logger.Warning("获取柜台包速响应数据失败 for node {Node}", node);
                return null;
            }
            var parseResponse = JsonHelper.ParseArchiverCounterData(counterResponse);
            if (parseResponse == null)
            {
                _logger.Warning("解析柜台包速响应数据失败 for node {Node}", node);
                return null;
            }
            string data = JsonHelper.SerializeToJson(parseResponse);

            if (string.IsNullOrWhiteSpace(data))
            {
                _logger.Warning("序列化柜台包速数据失败 for node {Node}", node);
                return null;
            }
            object? result = JsonHelper.DeserializeJson<object>(data);
            return result;
        }
        /// <summary>
        /// 构建柜台查询请求体
        /// </summary>
        private static string BuildCounterQueryBody(string counterName, string startTime, string endTime)
        {
            string expr = $"sum(rate(csc_bp_func_count_total{{appName='{counterName}'}}[1m]))";

            return $$"""
            {
                "queries": [
                    {
                        "refId": "A",
                        "expr": "{{expr}}",
                        "range": true,
                        "instant": false,
                        "datasource": {
                            "type": "prometheus",
                            "uid": "p1J242_Sk"
                        },
                        "editorMode": "code",
                        "legendFormat": "__auto",
                        "hide": false,
                        "exemplar": false,
                        "requestId": "21276A",
                        "utcOffsetSec": 0,
                        "scopes": [],
                        "adhocFilters": [],
                        "interval": "",
                        "datasourceId": 38,
                        "intervalMs": 15000,
                        "maxDataPoints": 1577
                    }
                ],
                "from": "{{startTime}}",
                "to": "{{endTime}}"
            }
            """;
        }

        /// <summary>
        /// 查询柜台数据
        /// </summary>
        private async Task<string> QueryCounterDataAsync(string body)
        {
            string cookie = await GetCookie();
            string url = $"http://{_grafanaIp}:{_grafanaPort}/api/ds/query?ds_type=prometheus&requestId=explore_gf0";
            if (ConfigInfo.CounterMockEnabled())
            {
                var mockCounterResponse = "{\"results\":{\"A\":{\"status\":200,\"frames\":[{\"schema\":{\"refId\":\"A\",\"meta\":{\"type\":\"timeseries-multi\",\"typeVersion\":[0,1],\"custom\":{\"resultType\":\"matrix\"},\"executedQueryString\":\"Expr: sum(rate(csc_bp_func_count_total{appName='子系统-节点一'}[1m]))\\nStep: 15s\"},\"fields\":[{\"name\":\"Time\",\"type\":\"time\",\"typeInfo\":{\"frame\":\"time.Time\"},\"config\":{\"interval\":15000}},{\"name\":\"Value\",\"type\":\"number\",\"typeInfo\":{\"frame\":\"float64\"},\"labels\":{},\"config\":{\"displayNameFromDS\":\"sum(rate(csc_bp_func_count_total{appName='子系统-节点一'}[1m]))\"}}]},\"data\":{\"values\":[[1759134300000,1759134315000,1759134330000,1759134345000,1759134360000,1759134375000,1759134390000,1759134405000,1759134420000,1759134435000,1759134450000,1759134465000,1759134480000,1759134495000,1759134510000,1759134525000,1759134540000,1759134555000,1759134570000,1759134585000,1759134600000],[1009.2877996026111,1025.092816137028,1120.728198030538,970.8475161055703,1118.6698285463956,1003.1586643055184,1010.5527775900794,1031.7332306198516,1045.4387036676508,1188.4422736004817,1033.4089619560978,1183.3143683229646,1001.5048428540648,1001.0941419550256,996.6394477799287,1010.3012155053693,1140.5817724917981,980.2366729137191,1086.9407926144531,958.7162687567871,958]]}}]}}} ";
                return mockCounterResponse;
            }
            string response = await _httpRequestService.PromPostAsync(url, body, cookie);
            if (ConfigInfo.PromApiLogEnabled())
            {
                _logger.Information("请求 URL: {url}", url);
                _logger.Information("请求 Body: {RequestBody}", body);
                _logger.Information("响应 Body: {ResponseBody}", response);
            }
            return response;
        }

        #endregion
    }
}