using DocumentFormat.OpenXml.Wordprocessing;
using Google.Protobuf;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Serilog;
using Serilog.Core;
using SPBody.Controllers;
using SPBody.Helpers;
using System.Text;
using ILogger = Serilog.ILogger;

namespace SPBody.Services
{
    public class TestServerAPI : IDisposable
    {
        private readonly HttpRequestService _httpRequestService; 
        private static readonly ILogger _logger = Log.ForContext<TestServerAPI>();

        // Token管理 - 使用实例字段 + 读写锁保证线程安全
        private string _accessToken = string.Empty;
        private DateTime _tokenExpireTime = DateTime.MinValue;
        private static readonly SemaphoreSlim _tokenLock = new(1, 1);
        private readonly TimeSpan _tokenExpireBuffer = TimeSpan.FromMinutes(5); // Token过期前5分钟刷新

        private readonly string _testServerIp;
        private readonly string _testServerPort;
        private readonly string _username;
        private readonly string _password;

        private bool _disposed = false;
        //private readonly bool logEnabled;


        public TestServerAPI(HttpRequestService httpRequestService)
        {
            _httpRequestService = httpRequestService ?? throw new ArgumentNullException(nameof(httpRequestService));
            _testServerIp = ConfigInfo.TestServerIp();
            _testServerPort = ConfigInfo.TestServerPort();
            _username = ConfigInfo.TestServerUname();
            _password = ConfigInfo.TestServerPword();
        }

        #region 公共业务方法

        public async Task<Stream?> GetLinkImageAsync(string? planid)
        {
            if (string.IsNullOrWhiteSpace(planid)) return null;
            string response = await GetPlanApi(planid);
            if (string.IsNullOrWhiteSpace(response)) return null;
            string linkImageId = JsonHelper.JsonGetValueByPath("$.image_file_list.[0].id", response);
            if (string.IsNullOrWhiteSpace(linkImageId)) return null;
            return await GetLinkImageApi(linkImageId);
        }

        public async Task<string?> GetLinkIpsAsync(string planid)
        {
            if (string.IsNullOrWhiteSpace(planid)) return string.Empty;
            string? response = await GetPlanApi(planid);
            if (string.IsNullOrWhiteSpace(response)) return null;
            var objectResponse = JsonHelper.TryParseToJObject(response);
            if (objectResponse == null) return null;
            var ipFileId = objectResponse.SelectToken("$.ip_file_list.[0].id");
            if (ipFileId == null) return null;
            string ipFileJson = await GetIpFileApi(ipFileId.ToString());
            return ipFileJson;
        }
        public async Task<List<List<string>>> GetSceneMonitorIpsAsync(string? planId, string taskId)
        {
            if (ConfigInfo.TestMockEnabled())
            {
                List<List<string>> mockMonitorIps =
                [
                    ["mock手机", "mock接入", "172.28.4.40"],
                    ["mock手机", "mock交易", "10.17.40.181"],
                    ["mock集中", "mockKCXP", "10.17.43.97"]
                ];
                return mockMonitorIps;
            }


            // 1. 优先从 task 获取
            var ipFileId1 = await GetSceneIpFileIdAsync(taskId);
            if (!string.IsNullOrWhiteSpace(ipFileId1))
            {
                var promIpList1 = await GetPromIpsAsync(ipFileId1);
                if (promIpList1 != null && promIpList1.Count > 0)
                {
                    return promIpList1;
                }
            }

            // 2. 其次从 case 获取
            var caseId = await GetCaseIdAsync(taskId);
            if (!string.IsNullOrWhiteSpace(caseId))
            {
                var ipFileId2 = await GetCaseIpFileIdAsync(caseId);//GetCaseIpFileId
                if (!string.IsNullOrWhiteSpace(ipFileId2))
                {
                    var promIpList2 = await GetPromIpsAsync(ipFileId2);
                    if (promIpList2 != null && promIpList2.Count > 0)
                    {
                        return promIpList2;
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(planId))
            {
                // 3. 最后从 plan 获取
                var ipFileId3 = await GetPlanIpFileIdAsync(planId);
                if (!string.IsNullOrWhiteSpace(ipFileId3))
                {
                    var promIpList3 = await GetPromIpsAsync(ipFileId3);
                    if (promIpList3 != null && promIpList3.Count > 0)
                    {
                        return promIpList3;
                    }
                }
            }
            return [];
        }

        public async Task<string?> GetPlanIpFileIdAsync(string planid)
        {
            if (string.IsNullOrWhiteSpace(planid)) return null;
            string response = await GetPlanApi(planid);
            if (string.IsNullOrWhiteSpace(response)) return null;
            string ipFileId = JsonHelper.JsonGetValueByPath("$.ip_file_list.[0].id", response);
            return string.IsNullOrWhiteSpace(ipFileId) ? null : ipFileId;
        }

        public async Task<string?> GetCaseIpFileIdAsync(string caseId)
        {
            string response = await GetCaseApi(caseId);
            if (string.IsNullOrWhiteSpace(response)) return null;
            string ipFileId = JsonHelper.JsonGetValueByPath("$.ip_file_list.[0].id", response);
            return string.IsNullOrWhiteSpace(ipFileId) ? null : ipFileId;
        }

        public async Task<List<List<string>>?> GetLinkIpList(string? planId)
        {
            if (string.IsNullOrWhiteSpace(planId)) return null;
            string? ipFileResponse = await GetLinkIpsAsync(planId);
            if (string.IsNullOrWhiteSpace(ipFileResponse)) return null;
            var ipList = Tools.LinkIpsToList(ipFileResponse);
            return ipList;
        }

        public async Task<string?> GetSceneIdAsync(string taskId)
        {
            string response = await GetTaskInfoApi(taskId);
            if (string.IsNullOrWhiteSpace(response)) return null;
            string sceneId = JsonHelper.JsonGetValueByPath("$.scenario_id", response);
            return string.IsNullOrWhiteSpace(sceneId) ? null : sceneId;
        }

        public async Task<string?> GetSceneIpFileIdAsync(string taskId)
        {
            string taskResponse = await GetTaskInfoApi(taskId);
            if (string.IsNullOrWhiteSpace(taskResponse)) return null;
            string sceneId = JsonHelper.JsonGetValueByPath("$.scenario_id", taskResponse);
            if (string.IsNullOrWhiteSpace(sceneId)) return null;
            string sceneReponse = await GetSceneApi(sceneId);
            string ipFileId = JsonHelper.JsonGetValueByPath("$.ip_file_list.[0].id", sceneReponse);
            return string.IsNullOrWhiteSpace(ipFileId) ? null : ipFileId;
        }

        public async Task<string[]?> GetSceneRemarkAsync(string sceneId)
        {
            string response = await GetSceneApi(sceneId);
            if (string.IsNullOrWhiteSpace(response)) return null;
            string remark = JsonHelper.JsonGetValueByPath("$.remark", response);
            string[] remarkArr = remark.Split('\n');
            if (string.IsNullOrWhiteSpace(remark)) return null;
            return remarkArr;
        }
        //业务-获取测试版本
        public async Task<string> GetTestVersionAsync(string? planid)
        {
            if (string.IsNullOrWhiteSpace(planid)) return string.Empty;
            string response = await GetPlanApi(planid);
            if (string.IsNullOrWhiteSpace(response)) return string.Empty;
            var objectResponse = JsonHelper.TryParseToJObject(response);
            if (objectResponse == null) return string.Empty;
            var tokenResponse = objectResponse.SelectToken("$.test_version");
            if (tokenResponse == null) return string.Empty;
            string testVersion = tokenResponse.ToString();
            return testVersion;
        }

        //业务-获取测试人
        public async Task<string> GetTesterAsync(string? planid)
        {
            if (string.IsNullOrWhiteSpace(planid)) return string.Empty;
            string response = await GetPlanApi(planid);
            if (string.IsNullOrWhiteSpace(response)) return string.Empty;
            var objectResponse = JsonHelper.TryParseToJObject(response);
            if (objectResponse == null) return string.Empty;
            var tokenResponse = objectResponse.SelectToken("$.tester");
            if (tokenResponse == null) return string.Empty;
            string tester = tokenResponse.ToString();
            return tester;
        }

        /// <summary>
        /// 获取全链路图
        /// </summary>
        /// <param name="planId">计划ID</param>
        /// <returns>图片流，可返回空</returns>
        //public async Task<Stream?> GetLinkImageAsync(string planId)
        //{
        //    if (string.IsNullOrWhiteSpace(planId))
        //        return null;
        //
        //    var planResponse = await GetPlanByIdAsync(planId);
        //    var linkImageId = ExtractLinkImageId(planResponse);
        //
        //    if (string.IsNullOrWhiteSpace(linkImageId))
        //        return null;
        //
        //    return await GetLinkImageByIdAsync(linkImageId);
        //}

        /// <summary>
        /// 获取计划名称
        /// </summary>
        public async Task<string> GetPlanNameAsync(string? planId)
        {
            if (string.IsNullOrWhiteSpace(planId))
                return "";

            var response = await GetPlanApi(planId);
            var planName = JsonHelper.JsonGetValueByPath("$.application_name", response);

            if (string.IsNullOrWhiteSpace(planName))
                return "";

            return planName;
        }

        /// <summary>
        /// 获取压力机IP列表
        /// </summary>
        public async Task<List<string>?> GetMachineListAsync(string taskId)
        {
            if (string.IsNullOrWhiteSpace(taskId))
                return null;

            var response = await GetTaskInfoApi(taskId);
            var machineList = ExtractMachineIps(response);

            if (machineList.Count == 0)
                return null;

            return machineList;
        }

        /// <summary>
        /// 获取聚合数据
        /// </summary>
        public async Task<string?> GetAggDataAsync(string taskId)
        {
            if (string.IsNullOrWhiteSpace(taskId))
                return null;

            var response = await GetResultReportAsync(taskId);
            if (!IsSuccessfulResponse(response))
                return null;

            return response;
        }
        public async Task<List<Agg>?> GetArchiverAggDataAsync(string taskId)
        {
            var aggResponse = await GetAggDataAsync(taskId);
            if (string.IsNullOrWhiteSpace(aggResponse))
            {
                _logger.Error("获取任务 {ReportId} 的聚合数据失败", taskId);
                return null;
            }
            var dataList = JsonHelper.ParseAggData(aggResponse);
            if (dataList == null || dataList.Count == 0)
            {
                _logger.Error("解析任务 {ReportId} 的聚合数据为空", taskId);
                return null;
            }

            var aggList = new List<Agg>();
            foreach (var data in dataList)
            {
                var agg = new Agg
                {
                    Taskid = taskId,
                    Label = data.Label,
                    Sample = data.Samples,
                    Avg = data.Average,
                    Median = data.Median,
                    Pct90 = data.Line90Percent,
                    Pct95 = data.Line95Percent,
                    Pct99 = data.Line99Percent,
                    Min = data.Min,
                    Max = data.Maximum,
                    Error = data.ErrorPercent,
                    Tps = data.Throughput,
                    Rb = data.ReceivedKbPerSec,
                    Sb = data.SentKbPerSec,
                };
                aggList.Add(agg);
            }
            return aggList;
        }

        /// <summary>
        /// 获取TPS数据
        /// </summary>
        public async Task<string?> GetTpsDataAsync(string taskId,string type)
        {
            if (string.IsNullOrWhiteSpace(taskId))
                return null;

            var response = await GetRealTimeDataAsync(taskId, type);
            if (!IsSuccessfulResponse(response))
                return null;

            return response;
        }

        public async Task<Tps?> GetArchiverTpsDataAsync(string taskId)
        {
            var timesResponse = await GetTpsDataAsync(taskId, "TIMES");
            var countResponse = await GetTpsDataAsync(taskId, "COUNT");
            var throughputResponse = await GetTpsDataAsync(taskId, "THROUGHPUT");
            var totalTpsSplitResponse = await GetTpsDataAsync(taskId, "TOTAL_TPS_SPLIT");
            var transactionTpsSplitResponse = await GetTpsDataAsync(taskId, "TRANSACTION_TPS_SPLIT");
            var errorResponse = await GetTpsDataAsync(taskId, "ERROR");
            var errorInfoResponse = await GetTpsDataAsync(taskId, "ERROT_INFO");
            return new Tps
            {
                Taskid = taskId,
                Times = timesResponse ?? "",
                Count = countResponse ?? "",
                Throughput = throughputResponse ?? "",
                Total_tps_split = totalTpsSplitResponse ?? "",
                Transaction_tps_split = transactionTpsSplitResponse ?? "",
                Error = errorResponse ?? "",
                Error_info = errorInfoResponse ?? ""
            };
        }

        /// <summary>
        /// 获取用例ID
        /// </summary>
        public async Task<string?> GetCaseIdAsync(string taskId)
        {
            if (string.IsNullOrWhiteSpace(taskId))
                return null;

            var response = await GetTaskInfoApi(taskId);
            var caseId = JsonHelper.JsonGetValue("jmeter_case", response);

            if (string.IsNullOrWhiteSpace(caseId))
                return null;

            return caseId;
        }



        /// <summary>
        /// 获取压测基本信息
        /// </summary>
        public async Task<TestBaseInfo?> GetBaseInfoFullAsync(string taskId)
        {
            if (string.IsNullOrWhiteSpace(taskId))
                return null;

            var response = await GetTaskInfoApi(taskId);
           // string response = "{ \t\"task_id\": \"TASK1779936776388\", \t\"creator_name\": \"root\", \t\"scenario_name\": \"场景2\", \t\"scenario_id\": 436, \t\"jmeter_case\": 431, \t\"case_name\": \"TOP29\", \t\"jmx_file_list\": [ \t\t{ \t\t\t\"id\": 19649, \t\t\t\"create_time\": \"2026-05-28 09:56:10\", \t\t\t\"update_time\": \"2026-05-28 09:57:14\", \t\t\t\"name\": \"top37_2_吞吐量.jmx\", \t\t\t\"type\": \"application/xml\", \t\t\t\"path\": \"/opt/easyJmeter/server/parameter/蜻蜓点金-0528/TOP29/top37_2_吞吐量.jmx\", \t\t\t\"url\": \"file:///opt/easyJmeter/server/parameter/蜻蜓点金-0528/TOP29/top37_2_吞吐量.jmx\", \t\t\t\"size\": 33992, \t\t\t\"cut\": false, \t\t\t\"origin_id\": null, \t\t\t\"task_id\": null \t\t} \t], \t\"csv_file_list\": [], \t\"jar_file_list\": [], \t\"ip_file_list\": [ \t\t{ \t\t\t\"id\": 19650, \t\t\t\"create_time\": \"2026-05-28 09:56:55\", \t\t\t\"update_time\": \"2026-05-28 09:56:55\", \t\t\t\"name\": \"ip - 用例.ini\", \t\t\t\"type\": \"text/plain\", \t\t\t\"path\": \"/opt/easyJmeter/server/ip/ip - 用例.ini\", \t\t\t\"url\": \"file:///opt/easyJmeter/server/ip/ip - 用例.ini\", \t\t\t\"size\": 727, \t\t\t\"cut\": false, \t\t\t\"origin_id\": null, \t\t\t\"task_id\": null \t\t} \t], \t\"num_threads\": 750, \t\"duration\": 122, \t\"ramp_time\": 1, \t\"qps_limit\": null, \t\"machine_list\": [ \t\t{ \t\t\t\"id\": 33, \t\t\t\"create_time\": \"2026-04-20 16:23:56\", \t\t\t\"update_time\": \"2026-05-28 11:38:30\", \t\t\t\"name\": \"10.254.241.72\", \t\t\t\"address\": \"10.254.241.72\", \t\t\t\"username\": \"ebus\", \t\t\t\"password\": \"Zxjt1qaz!@#$\", \t\t\t\"path\": \"/opt/easyJmeter/apache-jmeter-5.6.3\", \t\t\t\"version\": \"1.2.2.0\", \t\t\t\"is_online\": true, \t\t\t\"jmeter_status\": { \t\t\t\t\"value\": 0, \t\t\t\t\"desc\": \"空闲\" \t\t\t} \t\t}, \t\t{ \t\t\t\"id\": 34, \t\t\t\"create_time\": \"2026-04-20 16:24:17\", \t\t\t\"update_time\": \"2026-05-28 11:38:30\", \t\t\t\"name\": \"10.254.241.73\", \t\t\t\"address\": \"10.254.241.73\", \t\t\t\"username\": \"ebus\", \t\t\t\"password\": \"Zxjt1qaz!@#$\", \t\t\t\"path\": \"/opt/easyJmeter/apache-jmeter-5.6.3\", \t\t\t\"version\": \"1.2.2.0\", \t\t\t\"is_online\": true, \t\t\t\"jmeter_status\": { \t\t\t\t\"value\": 0, \t\t\t\t\"desc\": \"空闲\" \t\t\t} \t\t}, \t\t{ \t\t\t\"id\": 35, \t\t\t\"create_time\": \"2026-04-20 16:24:36\", \t\t\t\"update_time\": \"2026-05-28 11:38:30\", \t\t\t\"name\": \"10.254.241.74\", \t\t\t\"address\": \"10.254.241.74\", \t\t\t\"username\": \"ebus\", \t\t\t\"password\": \"Zxjt1qaz!@#$\", \t\t\t\"path\": \"/opt/easyJmeter/apache-jmeter-5.6.3\", \t\t\t\"version\": \"1.2.2.0\", \t\t\t\"is_online\": true, \t\t\t\"jmeter_status\": { \t\t\t\t\"value\": 0, \t\t\t\t\"desc\": \"空闲\" \t\t\t} \t\t} \t], \t\"machine_num\": 3, \t\"granularity\": 10, \t\"realtime\": null, \t\"log_level\": null, \t\"remark\": \"\", \t\"result\": { \t\t\"value\": 1, \t\t\"desc\": \"成功\" \t}, \t\"create_time\": \"2026-05-28 10:52:27\", \t\"update_time\": \"2026-05-28 10:54:33\", \t\"address\": null, \t\"ip\": null }";
            try
            {
                return new TestBaseInfo
                {
                    Taskid = JsonHelper.JsonGetValue("task_id", response),
                    NumThreads = JsonHelper.JsonGetValue("num_threads", response),
                    Duration = JsonHelper.JsonGetValue("duration", response),
                    RampTime = JsonHelper.JsonGetValue("ramp_time", response),
                    CaseName = JsonHelper.JsonGetValue("case_name", response),
                    QpsLimit = JsonHelper.JsonGetValue("qps_limit", response),
                    MachineList = string.Join(" ", ExtractJmeterIps(response)),
                    IpFileId = JsonHelper.JsonGetValueByPath("$.ip_file_list.[0].id", response),
                    CreatorName = JsonHelper.JsonGetValue("creator_name", response),
                    ScenarioName = JsonHelper.JsonGetValue("scenario_name", response),
                    MachineNum = JsonHelper.JsonGetValue("machine_num", response),
                    Granularity = JsonHelper.JsonGetValue("granularity", response),
                    RealTime = JsonHelper.JsonGetValue("realtime", response),
                    LogLevel = JsonHelper.JsonGetValue("log_level", response),
                    Remark = JsonHelper.JsonGetValue("remark", response),
                    ResultDesc = JsonHelper.JsonGetValueByPath("$.result.desc", response),
                    CreateTime = JsonHelper.JsonGetValue("create_time", response),
                    UpdateTime = JsonHelper.JsonGetValue("update_time", response),
                    JmxFileName = GetFileName("jmx_file_list"),
                    CsvFileName = GetFileName("csv_file_list"),
                    JarFileName = GetFileName("jar_file_list"),
                };

                string GetFileName(string key)
                {
                    var fileListStr = JsonHelper.JsonGetValue(key, response);
                    var fileObjList = JsonHelper.JsonArrToObjList(fileListStr);
                    var fileNameList = new List<string>();
                    foreach (var fileObj in fileObjList)
                    {
                        var name = fileObj["name"];
                        if (name != null)
                            fileNameList.Add(name.ToString());
                    }
                    return string.Join(" ", fileNameList);
                }
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "解析任务 {ReportId} 基本信息失败", taskId);
                return null;
            }
        }
        public async Task<TestBaseInfo?> GetBaseInfoAsync(string taskId)
        {
            if (string.IsNullOrWhiteSpace(taskId))
                return null;

            var response = await GetTaskInfoApi(taskId);

            try
            {
                return new TestBaseInfo
                {
                    NumThreads = JsonHelper.JsonGetValue("num_threads", response),
                    Duration = JsonHelper.JsonGetValue("duration", response),
                    RampTime = JsonHelper.JsonGetValue("ramp_time", response),
                    CaseName = JsonHelper.JsonGetValue("case_name", response),
                    QpsLimit = JsonHelper.JsonGetValue("qps_limit", response),
                    MachineList = string.Join(" ",ExtractJmeterIps(response)),
                    IpFileId = JsonHelper.JsonGetValueByPath("$.ip_file_list.[0].id", response),
                };
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "解析任务 {ReportId} 基本信息失败", taskId);
                return null;
            }
        }

        /// <summary>
        /// 获取已完成任务的起止时间
        /// </summary>
        public async Task<TestTimeInfo?> GetTestTimeCompletedAsync(string taskId)
        {
            if (string.IsNullOrWhiteSpace(taskId))
                return null;

            var response = await GetResultLogAsync(taskId);

            try
            {
                return new TestTimeInfo
                {
                    StartTime = JsonHelper.JsonGetValueByPath("$.[1].logs[0].create_time", response),
                    EndTime = JsonHelper.JsonGetValueByPath("$.[1].logs[0].update_time", response)
                };
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "解析任务 {ReportId} 时间信息失败", taskId);
                return null;
            }
        }

        public async Task<List<List<string>>> GetPromIpsAsync(string ipFileId)
        {
            string response = await GetIpFileApi(ipFileId);
            bool isJson = JsonHelper.IsValidJson(response);
            if (!isJson)
            {
                _logger.Warning(response);
                return [];
            }

            JObject jsonData = JObject.Parse(response);
            try
            {
                List<List<string>> result = [.. jsonData.Properties()
                   .SelectMany(category =>
                       ((JObject)category.Value).Properties()
                           .SelectMany(service =>
                               ((JArray)service.Value)
                                   .Select(ip =>
                                       new List<string> { category.Name, service.Name, ip.ToString() }
                                   )
                           )
                   )];
                return result;
            }
            catch (InvalidCastException e)
            {
                _logger.Warning($"解析普米响应体时发生异常：{e.Message}");
                return [];
            }
        }

        /// <summary>
        /// 获取项目/用例名称
        /// </summary>
        public async Task<ProjectCaseInfo?> GetProjectCaseNameAsync(string taskId)
        {
            if (string.IsNullOrWhiteSpace(taskId))
                return null;

            var response = await GetTaskInfoApi(taskId);

            if (!JsonHelper.IsValidJson(response))
                return null;

            try
            {
                var caseId = JsonHelper.JsonGetValue("jmeter_case", response);
                var caseName = JsonHelper.JsonGetValue("case_name", response);
                var sceneName = JsonHelper.JsonGetValue("scenario_name", response);

                var caseResponse = await GetCaseApi(caseId);
                var projectName = JsonHelper.JsonGetValueByPath("$.[0].project_name", caseResponse);
                var caseDesc = JsonHelper.JsonGetValueByPath("$.description", caseResponse);

                return new ProjectCaseInfo
                {
                    ProjectName = projectName,
                    CaseName = caseName,
                    CaseId = caseId,
                    CaseDesc = caseDesc,
                    SceneName = sceneName
                };
            }
            catch
            (Exception ex)
            {
                _logger.Error(ex, "解析任务 {ReportId} 项目/用例名称失败", taskId);
                return null;
            }
        }
        public async Task<string?> GetCaseDescAsync(string taskId)
        {
            if (string.IsNullOrWhiteSpace(taskId))
                return null;

            var response = await GetTaskInfoApi(taskId);

            if (!JsonHelper.IsValidJson(response))
                return null;

            try
            {
                var caseId = JsonHelper.JsonGetValue("jmeter_case", response);
                var caseResponse = await GetCaseApi(caseId);
                var caseDesc = JsonHelper.JsonGetValueByPath("$.description", caseResponse);

                return caseDesc;
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "解析任务 {ReportId} 项目/用例名称失败2", taskId);
                return null;
            }
        }

        /// <summary>
        /// 获取项目ID
        /// </summary>
        public async Task<string?> GetProjectIdAsync(string taskId)
        {
            if (string.IsNullOrWhiteSpace(taskId))
                return null;

            try
            {
                // 1. 获取并解析任务信息
                var response = await GetTaskInfoApi(taskId);
                var taskJson = JsonHelper.TryParseToJObject(response);

                if (taskJson == null || !IsSuccessfulResponse(response))
                {
                    _logger.Warning("获取任务 {ReportId} 信息失败", taskId);
                    return null;
                }

                // 2. 提取 caseId
                var caseId = taskJson["jmeter_case"]?.ToString();
                if (string.IsNullOrWhiteSpace(caseId))
                {
                    _logger.Warning("任务 {ReportId} 中未找到 caseId", taskId);
                    return null;
                }

                // 3. 获取并解析用例信息
                var caseResponse = await GetCaseApi(caseId);
                var caseJson = JsonHelper.TryParseToJObject(caseResponse);

                if (caseJson == null || !IsSuccessfulResponse(caseResponse))
                {
                    _logger.Warning("获取用例 {CaseId} 信息失败", caseId);
                    return null;
                }

                // 4. 提取 projectId（使用 SelectToken 更安全）
                var projectId = caseJson.SelectToken("$.[0].project")?.ToString();

                if (string.IsNullOrWhiteSpace(projectId))
                {
                    _logger.Warning("用例 {CaseId} 中未找到 projectId", caseId);
                    return null;
                }

                return projectId;
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "获取任务 {ReportId} 的项目ID失败", taskId);
                return null;
            }
        }



        #endregion

        #region 私有API方法
        private async Task<Stream?> GetLinkImageApi(string linkImageId)
        {
            string url = $"http://{_testServerIp}:{_testServerPort}/ept/files/download?id={linkImageId}";
            Stream? responseStream = await HttpRequestImageWithAuthAsync(url);
            if (ConfigInfo.TestApiLogEnabled())
            {
                _logger.Information("请求 URL: {url}", url);
                _logger.Information("响应 BodyLength: {ResponseBodyLength}", responseStream?.Length);
            }
            return responseStream;
        }
        private async Task<string> GetIpFileApi(string ipFileId)
        {
            string url = $"http://{_testServerIp}:{_testServerPort}/ept/files/readIp?fileId={ipFileId}";
            var response = await HttpRequestWithAuthAsync(HttpMethod.Get, url);
            if (ConfigInfo.TestApiLogEnabled())
            {
                _logger.Information("请求 URL: {url}", url);
                _logger.Information("响应 Body: {ResponseBody}", response);
            }
            return response;
        }
        private async Task<string> GetCaseApi(string caseId)
        {
            string url = $"http://{_testServerIp}:{_testServerPort}/ept/cases/info?id={caseId}";
            var response = await HttpRequestWithAuthAsync(HttpMethod.Get, url);
            if (ConfigInfo.TestApiLogEnabled())
            {
                _logger.Information("请求 URL: {url}", url);
                _logger.Information("响应 Body: {ResponseBody}", response);
            }
            return response;
        }

        private async Task<string> GetTaskInfoApi(string taskid)
        {
            string url = $"http://{_testServerIp}:{_testServerPort}/ept/tasks/info?taskId={taskid}";
            var response = await HttpRequestWithAuthAsync(HttpMethod.Get, url);
            if (ConfigInfo.TestApiLogEnabled())
            {
                _logger.Information("请求 URL: {url}", url);
                _logger.Information("响应 Body: {ResponseBody}", response);
            }
            return response;
        }
        private async Task<string> GetSceneApi(string sceneId)
        {
            string url = $"http://{_testServerIp}:{_testServerPort}/ept/scenarios/query?id={sceneId}";
            var response = await HttpRequestWithAuthAsync(HttpMethod.Get, url);
            if (ConfigInfo.TestApiLogEnabled())
            {
                _logger.Information("请求 URL: {url}", url);
                _logger.Information("响应 Body: {ResponseBody}", response);
            }
            return response;
        }
        //接口-获取计划信息
        private async Task<string> GetPlanApi(string planId)
        {
            string url = $"http://{_testServerIp}:{_testServerPort}/ept/testplans/query?id={planId}";
            var response = await HttpRequestWithAuthAsync(HttpMethod.Get, url);
            if (ConfigInfo.TestApiLogEnabled())
            {
                _logger.Information("请求 URL: {url}", url);
                _logger.Information("响应 Body: {ResponseBody}", response);
            }
            return response;
        }
        private async Task<string> LoginAsync()
        {
            var url = $"http://{_testServerIp}:{_testServerPort}/ept/user/login";
            var body = $"{{\"captcha\": \"\", \"username\": \"{_username}\", \"password\": \"{_password}\"}}";
            var response = await _httpRequestService.TestServerPostAsync(HttpMethod.Post, url, body);
            if (ConfigInfo.TestApiLogEnabled())
            {
                _logger.Information("请求 URL: {url}", url);
                _logger.Information("请求 Body: {RequestBody}", body);
                _logger.Information("响应 Body: {ResponseBody}", response);
            }
            return response;
        }




        private async Task<string> GetResultLogAsync(string taskId)
        {
            var url = $"http://{_testServerIp}:{_testServerPort}/ept/tasks/log?taskId={taskId}";
            if (ConfigInfo.TestMockEnabled())
            {
                var mockResponse = "[{\"create_time\":\"2026-05-07 17:31:16\",\"logs\":[{\"id\":7588,\"create_time\":\"2026-05-07 17:31:16\",\"update_time\":\"2026-05-07 17:31:16\",\"task_id\":\"TASK1778145333473\",\"status\":{\"value\":1,\"desc\":\"配置中\"},\"result\":true,\"address\":\"10.254.240.100\",\"machine\":39,\"jcase\":423}],\"status\":{\"value\":1,\"desc\":\"配置中\"}},{\"create_time\":\"2026-05-07 17:31:16\",\"logs\":[{\"id\":7589,\"create_time\":\"2026-05-07 17:31:16\",\"update_time\":\"2026-05-07 17:31:20\",\"task_id\":\"TASK1778145333473\",\"status\":{\"value\":2,\"desc\":\"运行中\"},\"result\":true,\"address\":\"10.254.240.100\",\"machine\":39,\"jcase\":423}],\"status\":{\"value\":2,\"desc\":\"运行中\"}},{\"create_time\":\"2026-05-07 17:31:20\",\"logs\":[{\"id\":7590,\"create_time\":\"2026-05-07 17:31:20\",\"update_time\":\"2026-05-07 17:31:20\",\"task_id\":\"TASK1778145333473\",\"status\":{\"value\":3,\"desc\":\"收集中\"},\"result\":true,\"address\":\"10.254.240.100\",\"machine\":39,\"jcase\":423}],\"status\":{\"value\":3,\"desc\":\"收集中\"}},{\"create_time\":\"2026-05-07 17:31:20\",\"logs\":[{\"id\":7591,\"create_time\":\"2026-05-07 17:31:20\",\"update_time\":\"2026-05-07 17:31:20\",\"task_id\":\"TASK1778145333473\",\"status\":{\"value\":4,\"desc\":\"清理中\"},\"result\":true,\"address\":\"10.254.240.100\",\"machine\":39,\"jcase\":423}],\"status\":{\"value\":4,\"desc\":\"清理中\"}}]";
                return mockResponse;
            }
            var response = await HttpRequestWithAuthAsync(HttpMethod.Get, url);
            if (ConfigInfo.TestApiLogEnabled())
            {
                _logger.Information("请求 URL: {url}", url);
                _logger.Information("响应 Body: {ResponseBody}", response);
            }
            return response;
        }

        private async Task<string> GetResultReportAsync(string taskId)
        {
            var url = $"http://{_testServerIp}:{_testServerPort}/ept/tasks/realTimeAggregateReport?taskId={taskId}";
            if (ConfigInfo.TestMockEnabled())
            {
                var mockAggResponse = "[ { \"jmeterScenario\": 416, \"Label\": \"TOTAL\", \"Average\": 11, \"Median\": 11, \"Throughput\": 10683, \"Sent KB/sec\": 15216, \"# Samples\": 416640, \"Maximum\": 80, \"Min\": 0, \"application\": \"TASK1776931924755\", \"caseName\": \"TOP37-密文\", \"jmeterCase\": 418, \"Received KB/sec\": 5642, \"95% Line\": 26, \"Error %\": \"0.00%\", \"projectName\": \"蜻蜓点金\", \"projectId\": 75, \"scenarioName\": \"1000并发-2台压力机\", \"90% Line\": 23, \"99% Line\": 34 }, { \"jmeterScenario\": 416, \"Label\": \"A11_/api/trade/ptjy/zhyw/zqlxcx\", \"Average\": 11, \"Median\": 12, \"Throughput\": 968, \"Sent KB/sec\": 1378, \"# Samples\": 37783, \"Maximum\": 68, \"Min\": 1, \"application\": \"TASK1776931924755\", \"caseName\": \"TOP37-密文\", \"jmeterCase\": 418, \"Received KB/sec\": 628, \"95% Line\": 28, \"Error %\": \"0.00%\", \"projectName\": \"蜻蜓点金\", \"projectId\": 75, \"scenarioName\": \"1000并发-2台压力机\", \"90% Line\": 23, \"99% Line\": 34 }, { \"jmeterScenario\": 416, \"Label\": \"A10_F_/api/trade/ptjy/ptyw/cccx\", \"Average\": 11, \"Median\": 11, \"Throughput\": 969, \"Sent KB/sec\": 1377, \"# Samples\": 37798, \"Maximum\": 60, \"Min\": 1, \"application\": \"TASK1776931924755\", \"caseName\": \"TOP37-密文\", \"jmeterCase\": 418, \"Received KB/sec\": 614, \"95% Line\": 27, \"Error %\": \"0.00%\", \"projectName\": \"蜻蜓点金\", \"projectId\": 75, \"scenarioName\": \"1000并发-2台压力机\", \"90% Line\": 24, \"99% Line\": 32 }, { \"jmeterScenario\": 416, \"Label\": \"A09_S_/api/trade/ptjy/ptyw/xjcpqycx\", \"Average\": 13, \"Median\": 12, \"Throughput\": 969, \"Sent KB/sec\": 1382, \"# Samples\": 37819, \"Maximum\": 60, \"Min\": 1, \"application\": \"TASK1776931924755\", \"caseName\": \"TOP37-密文\", \"jmeterCase\": 418, \"Received KB/sec\": 323, \"95% Line\": 30, \"Error %\": \"0.00%\", \"projectName\": \"蜻蜓点金\", \"projectId\": 75, \"scenarioName\": \"1000并发-2台压力机\", \"90% Line\": 26, \"99% Line\": 36 }, { \"jmeterScenario\": 416, \"Label\": \"A08_F_/api/trade/ptjy/ptyw/jysyxxcx\", \"Average\": 11, \"Median\": 11, \"Throughput\": 970, \"Sent KB/sec\": 1382, \"# Samples\": 37835, \"Maximum\": 72, \"Min\": 1, \"application\": \"TASK1776931924755\", \"caseName\": \"TOP37-密文\", \"jmeterCase\": 418, \"Received KB/sec\": 614, \"95% Line\": 27, \"Error %\": \"0.00%\", \"projectName\": \"蜻蜓点金\", \"projectId\": 75, \"scenarioName\": \"1000并发-2台压力机\", \"90% Line\": 24, \"99% Line\": 35 }, { \"jmeterScenario\": 416, \"Label\": \"A07_F_/api/trade/ptjy/ptyw/ggxqmmd\", \"Average\": 11, \"Median\": 11, \"Throughput\": 970, \"Sent KB/sec\": 1382, \"# Samples\": 37856, \"Maximum\": 71, \"Min\": 1, \"application\": \"TASK1776931924755\", \"caseName\": \"TOP37-密文\", \"jmeterCase\": 418, \"Received KB/sec\": 615, \"95% Line\": 27, \"Error %\": \"0.00%\", \"projectName\": \"蜻蜓点金\", \"projectId\": 75, \"scenarioName\": \"1000并发-2台压力机\", \"90% Line\": 24, \"99% Line\": 35 }, { \"jmeterScenario\": 416, \"Label\": \"A06_S_/api/trade/ptjy/ptyw/cbcx\", \"Average\": 13, \"Median\": 12, \"Throughput\": 971, \"Sent KB/sec\": 1380, \"# Samples\": 37874, \"Maximum\": 65, \"Min\": 1, \"application\": \"TASK1776931924755\", \"caseName\": \"TOP37-密文\", \"jmeterCase\": 418, \"Received KB/sec\": 310, \"95% Line\": 31, \"Error %\": \"0.00%\", \"projectName\": \"蜻蜓点金\", \"projectId\": 75, \"scenarioName\": \"1000并发-2台压力机\", \"90% Line\": 26, \"99% Line\": 40 }, { \"jmeterScenario\": 416, \"Label\": \"A05_F_/api/trade/ptjy/ptyw/zjkyscx2\", \"Average\": 11, \"Median\": 11, \"Throughput\": 971, \"Sent KB/sec\": 1385, \"# Samples\": 37898, \"Maximum\": 72, \"Min\": 1, \"application\": \"TASK1776931924755\", \"caseName\": \"TOP37-密文\", \"jmeterCase\": 418, \"Received KB/sec\": 615, \"95% Line\": 28, \"Error %\": \"0.00%\", \"projectName\": \"蜻蜓点金\", \"projectId\": 75, \"scenarioName\": \"1000并发-2台压力机\", \"90% Line\": 25, \"99% Line\": 35 }, { \"jmeterScenario\": 416, \"Label\": \"A04_S_/api/trade/ptjy/ptyw/dsztdrykcx\", \"Average\": 13, \"Median\": 13, \"Throughput\": 972, \"Sent KB/sec\": 1387, \"# Samples\": 37916, \"Maximum\": 63, \"Min\": 1, \"application\": \"TASK1776931924755\", \"caseName\": \"TOP37-密文\", \"jmeterCase\": 418, \"Received KB/sec\": 310, \"95% Line\": 29, \"Error %\": \"0.00%\", \"projectName\": \"蜻蜓点金\", \"projectId\": 75, \"scenarioName\": \"1000并发-2台压力机\", \"90% Line\": 23, \"99% Line\": 37 }, { \"jmeterScenario\": 416, \"Label\": \"A03_F_/api/trade/ptjy/ptyw/zccx\", \"Average\": 11, \"Median\": 11, \"Throughput\": 972, \"Sent KB/sec\": 1382, \"# Samples\": 37929, \"Maximum\": 80, \"Min\": 1, \"application\": \"TASK1776931924755\", \"caseName\": \"TOP37-密文\", \"jmeterCase\": 418, \"Received KB/sec\": 616, \"95% Line\": 29, \"Error %\": \"0.00%\", \"projectName\": \"蜻蜓点金\", \"projectId\": 75, \"scenarioName\": \"1000并发-2台压力机\", \"90% Line\": 25, \"99% Line\": 36 }, { \"jmeterScenario\": 416, \"Label\": \"A02_F_/api/trade/ptjy/ptyw/hqgtzt\", \"Average\": 12, \"Median\": 12, \"Throughput\": 973, \"Sent KB/sec\": 1385, \"# Samples\": 37957, \"Maximum\": 68, \"Min\": 1, \"application\": \"TASK1776931924755\", \"caseName\": \"TOP37-密文\", \"jmeterCase\": 418, \"Received KB/sec\": 709, \"95% Line\": 30, \"Error %\": \"0.00%\", \"projectName\": \"蜻蜓点金\", \"projectId\": 75, \"scenarioName\": \"1000并发-2台压力机\", \"90% Line\": 26, \"99% Line\": 38 }, { \"jmeterScenario\": 416, \"Label\": \"A01_S_/api/trade/ptjy/ptyw/dsztlsmmdcx2\", \"Average\": 5, \"Median\": 4, \"Throughput\": 973, \"Sent KB/sec\": 1391, \"# Samples\": 37975, \"Maximum\": 30, \"Min\": 0, \"application\": \"TASK1776931924755\", \"caseName\": \"TOP37-密文\", \"jmeterCase\": 418, \"Received KB/sec\": 283, \"95% Line\": 14, \"Error %\": \"0.00%\", \"projectName\": \"蜻蜓点金\", \"projectId\": 75, \"scenarioName\": \"1000并发-2台压力机\", \"90% Line\": 13, \"99% Line\": 17 } ]";
                return mockAggResponse;
            }
            var response = await HttpRequestWithAuthAsync(HttpMethod.Get, url);
            if (ConfigInfo.TestApiLogEnabled())
            {
                _logger.Information("请求 URL: {url}", url);
                _logger.Information("响应 Body: {ResponseBody}", response);
            }
            return response;
        }

        private async Task<string> GetRealTimeDataAsync(string taskId,string type)
        {
            var url = $"http://{_testServerIp}:{_testServerPort}/ept/tasks/realTimeData";
            var body = $"{{\"task_id\":\"{taskId}\",\"type\":\"{type}\"}}";

            if (ConfigInfo.TestMockEnabled())
            {
                if (type == "TIMES")
                {
                    var times = "{\"points\":[\"2026-04-23T15:43:50.589+08:00\",\"2026-04-23T15:44:00.589+08:00\",\"2026-04-23T15:44:10.589+08:00\",\"2026-04-23T15:44:18.737+08:00\"],\"granularity\":10,\"start\":\"2026-04-23 15:43:43\",\"endTime\":\"2026-04-23T15:44:18.737+08:00\",\"startTime\":\"2026-04-23T15:43:43.589+08:00\",\"end\":\"2026-04-23 15:44:18\"}";
                    return times;
                }
                else if (type == "COUNT")
                {
                    var count = "{\"count\":{\"all\":549582.0,\"A01_S_/api/trade/ptjy/ptyw/dsztlsmmdcx2\":549582.0},\"countError\":{\"all\":0.0}}";
                    return count;
                }
                else if (type == "THROUGHPUT")
                {
                    var throughput = "{\"all\":[[\"2026-04-23T15:43:50.589+08:00\",1328.8],[\"2026-04-23T15:44:00.589+08:00\",17785.0],[\"2026-04-23T15:44:10.589+08:00\",20245.2],[\"2026-04-23T15:44:18.737+08:00\",15599.2]],\"A01_S_/api/trade/ptjy/ptyw/dsztlsmmdcx2\":[[\"2026-04-23T15:43:50.589+08:00\",1328.8],[\"2026-04-23T15:44:00.589+08:00\",17785.0],[\"2026-04-23T15:44:10.589+08:00\",20245.2],[\"2026-04-23T15:44:18.737+08:00\",15599.2]]}";
                    return throughput;
                }
                else if (type == "TOTAL_TPS_SPLIT")
                {
                    var ranges = new (int Min, int Max)[]
                    {
                        (1, 20),
                        (10, 100),
                        (1100, 1300),
                        (10000, 15000),
                        (10000, 15000),
                        (100000, 150000),
                        (300000, 350000)
                    };

                    // 1. 随机选择一个范围
                    var random = new Random();
                    var selectedRange = ranges[random.Next(ranges.Length)];
                    int successValue = random.Next(selectedRange.Min, selectedRange.Max + 1);
                    int failedValue = random.Next(selectedRange.Min, selectedRange.Max + 1);


                    string total_tps_split = $@"{{""Failed Transactions per Second"":[[""2026-04-23T15:43:50.589+08:00"",{failedValue}],[""2026-04-23T15:44:00.589+08:00"",{failedValue}],[""2026-04-23T15:44:10.589+08:00"",{failedValue}],[""2026-04-23T15:44:18.737+08:00"",{failedValue}]],""Successful Transactions per Second"":[[""2026-04-23T15:43:50.589+08:00"",{successValue}],[""2026-04-23T15:44:00.589+08:00"",{successValue}],[""2026-04-23T15:44:10.589+08:00"",{successValue}],[""2026-04-23T15:44:18.737+08:00"",{successValue}]]}}";
                    return total_tps_split;
                }
                else if (type == "TRANSACTION_TPS_SPLIT")
                {
                    var transaction_tps_split = "{\"A01_S_/api/trade/ptjy/ptyw/dsztlsmmdcx2-failure\":[[\"2026-04-23T15:43:50.589+08:00\",0.0],[\"2026-04-23T15:44:00.589+08:00\",0.0],[\"2026-04-23T15:44:10.589+08:00\",0.0],[\"2026-04-23T15:44:18.737+08:00\",0.0]],\"A01_S_/api/trade/ptjy/ptyw/dsztlsmmdcx2-success\":[[\"2026-04-23T15:43:50.589+08:00\",17785.0],[\"2026-04-23T15:44:00.589+08:00\",20245.2],[\"2026-04-23T15:44:10.589+08:00\",15599.2],[\"2026-04-23T15:44:18.737+08:00\",15599.2]]}";
                    return transaction_tps_split;
                }
                else if (type == "ERROR")
                {
                    var error = "{\"all\":[[\"2026-04-23T15:43:50.589+08:00\",0.0],[\"2026-04-23T15:44:00.589+08:00\",0.0],[\"2026-04-23T15:44:10.589+08:00\",0.0],[\"2026-04-23T15:44:18.737+08:00\",0.0]]}";
                    return error;
                }
                else if (type == "ERROT_INFO")
                {
                    var error_info = "{\"task_id\":\"TASK1776930230432\",\"type\":\"ERROR_INFO\"}";
                    return error_info;
                }
                else
                {
                    return "{\"mock\":\"null\"}";
                }
            }
            var response = await HttpRequestWithAuthAsync(HttpMethod.Post, url, body);
            if (ConfigInfo.TestApiLogEnabled())
            {
                _logger.Information("请求 URL: {url}", url);
                _logger.Information("请求 Body: {RequestBody}", body);
                _logger.Information("响应 Body: {ResponseBody}", response);
            }
            return response;
        }

        #endregion

        #region 核心请求方法

        /// <summary>
        /// 带认证的HTTP请求（返回字符串）
        /// </summary>
        private async Task<string> HttpRequestWithAuthAsync(HttpMethod method, string url, string? body = null)
        {
            await EnsureValidTokenAsync();
            var configureRequest = CreateAuthRequestConfigure();
            return await _httpRequestService.TestServerPostAsync(method, url, body, configureRequest);
        }

        /// <summary>
        /// 带认证的HTTP请求（返回图片流）
        /// </summary>
        private async Task<Stream?> HttpRequestImageWithAuthAsync(string url)
        {
            await EnsureValidTokenAsync();
            var configureRequest = CreateAuthRequestConfigure();
            return await _httpRequestService.TestServerGetImageAsync(url, configureRequest);
        }

        /// <summary>
        /// 创建认证请求配置
        /// </summary>
        private Action<HttpRequestMessage> CreateAuthRequestConfigure()
        {
            return req =>
            {
                if (!string.IsNullOrWhiteSpace(_accessToken))
                {
                    req.Headers.Add("authorization", $"Bearer {_accessToken}");
                }
            };
        }

        #endregion

        #region Token管理

        /// <summary>
        /// 确保Token有效（线程安全）
        /// </summary>
        private async Task EnsureValidTokenAsync()
        {
            // 快速路径：Token有效且未过期
            if (IsTokenValid())
                return;

            await _tokenLock.WaitAsync();
            try
            {
                // 双重检查
                if (IsTokenValid())
                    return;

                await RefreshTokenAsync();
            }
            finally
            {
                _tokenLock.Release();
            }
        }

        /// <summary>
        /// 检查Token是否有效
        /// </summary>
        private bool IsTokenValid()
        {
            return !string.IsNullOrWhiteSpace(_accessToken) &&
                   DateTime.UtcNow < _tokenExpireTime;
        }

        /// <summary>
        /// 刷新Token
        /// </summary>
        private async Task RefreshTokenAsync()
        {
            _logger.Information("开始刷新Token");

            try
            {
                var loginResponse = await LoginAsync();
                ValidateLoginResponse(loginResponse);

                var newToken = JsonHelper.JsonGetValue("access_token", loginResponse);

                if (string.IsNullOrWhiteSpace(newToken))
                    throw new InvalidOperationException("获取到的access_token为空");

                _accessToken = newToken;
                // 设置过期时间（假设Token有效期1小时，提前5分钟刷新）
                _tokenExpireTime = DateTime.UtcNow.AddHours(1).Subtract(_tokenExpireBuffer);

                _logger.Information("Token刷新成功，过期时间: {ExpireTime}", _tokenExpireTime);
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "刷新Token失败");
                throw new InvalidOperationException("无法获取有效Token，请检查登录配置", ex);
            }
        }

        /// <summary>
        /// 验证登录响应
        /// </summary>
        private static void ValidateLoginResponse(string response)
        {
            if (!JsonHelper.IsValidJson(response))
            {
                _logger.Warning("登录响应不是有效的JSON: {Response}", response);
                throw new InvalidOperationException($"登录响应不是有效的JSON: {response}");
            }
            if (!response.Contains("access_token"))
            {
                _logger.Warning("登录响应中不包含access_token字段: {Response}", response);
                throw new InvalidOperationException($"登录响应中不包含access_token字段: {response}");
            }

        }

        /// <summary>
        /// 手动更新Token（保留原有接口兼容性）
        /// </summary>
        public async Task UpdateTokenAsync()
        {
            await RefreshTokenAsync();
        }

        #endregion

        #region 辅助方法

        private static string ExtractLinkImageId(string response)
        {
            return JsonHelper.JsonGetValueByPath("$.image_file_list.[0].id", response) ?? string.Empty;
        }

        private static List<string> ExtractMachineIps(string response)
        {
            var ipList = new List<string>();

            try
            {
                var objectResponse = JsonHelper.TryParseToJObject(response);
                if (objectResponse == null) return ipList;

                var machineList = objectResponse.SelectToken("$.machine_list");
                if (machineList == null) return ipList;

                foreach (JObject machineJob in machineList.Cast<JObject>())
                {
                    var ip = machineJob.SelectToken("address");
                    if (ip != null)
                    {
                        ipList.Add(ip.ToString());
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "解析压力机IP列表失败");
            }

            return ipList;
        }

        public static List<string> ExtractJmeterIps(string response)
        {
            var ipList = new List<string>();

            try
            {
                var jmeterArr = JsonHelper.JsonGetValue("machine_list", response);
                var jmeterObjList = JsonHelper.JsonArrToObjList(jmeterArr);

                foreach (JObject jmeterObj in jmeterObjList)
                {
                    var ip = jmeterObj["address"];
                    if (ip != null)
                    {
                        ipList.Add(ip.ToString());
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "解析JMeter IP列表失败");
            }

            return ipList;
        }


        private static bool IsSuccessfulResponse(string response)
        {
            if (string.IsNullOrWhiteSpace(response))
                return false;

            // 检查是否是错误响应
            var errorIndicators = new[] { "服务器未知错误", "远程服务器返回错误", "502 Bad Gateway" };

            foreach (var error in errorIndicators)
            {
                if (response.Contains(error))
                {
                    _logger.Warning("接口返回错误: {Response}", response);
                    return false;
                }
            }

            return JsonHelper.IsValidJson(response);
        }

        #endregion

        #region 公共辅助方法

        /// <summary>
        /// 聚合报告查询（示例方法，需要时可用）
        /// </summary>
        public async Task<string> GetAggregateReportAsync(DateTime startTime, DateTime endTime)
        {
            var url = $"http://{_testServerIp}:{_testServerPort}/ept/tasks/aggregateReport/search?showBackend=true";
            var body = $"{{\"application\":\"\",\"tags\":\"\",\"text\":\"\",\"start_time\":\"{startTime:yyyy-MM-dd HH:mm:ss}\",\"end_time\":\"{endTime:yyyy-MM-dd HH:mm:ss}\",\"project_name\":\"\",\"case_name\":\"\",\"scenario_name\":\"\",\"rtestplan\":\"\"}}";

            var response = await HttpRequestWithAuthAsync(HttpMethod.Post, url, body);
            if (ConfigInfo.TestApiLogEnabled())
            {
                _logger.Information("请求 URL: {url}", url);
                _logger.Information("请求 Body: {RequestBody}", body);
                _logger.Information("响应 Body: {ResponseBody}", response);
            }
            return response;
        }

        #endregion

        #region 数据模型

        public class TestBaseInfo
        {
            public string? Taskid { get; set; } = null;
            //并发线程数
            public string? NumThreads { get; set; } = null;
            //压测时长
            public string? Duration { get; set; } = null;
            //过渡时间                             
            public string? RampTime { get; set; } = null;
            //测试对象
            public string? CaseName { get; set; } = null;
            public string? QpsLimit { get; set; } = null;
            public string? IpFileId { get; set; } = null;
            //测试人员
            public string? CreatorName { get; set; } = null;
            //所属场景
            public string? ScenarioName { get; set; } = null;
            //测试结果
            public string? ResultDesc { get; set; } = null;
            //压测开始时间
            public string? CreateTime { get; set; } = null;
            //压测结束时间
            public string? UpdateTime { get; set; } = null;
            //日志等级
            public string? LogLevel { get; set; } = null;
            //压力机数量
            public string? MachineNum { get; set; } = null;
            //压力机列表
            public string? MachineList { get; set; } = null;
            //Jmx文件
            public string? JmxFileName { get; set; } = null;
            //Csv文件
            public string? CsvFileName { get; set; } = null;
            //Jar文件
            public string? JarFileName { get; set; } = null;
            //实时数据展示
            public string? RealTime { get; set; } = null;
            //报告时间采样颗粒度
            public string? Granularity { get; set; } = null;
            //测试备注
            public string? Remark { get; set; } = null;

        }

        public class TestTimeInfo
        {
            public string StartTime { get; set; } = string.Empty;
            public string EndTime { get; set; } = string.Empty;
        }

        public class ProjectCaseInfo
        {
            public string ProjectName { get; set; } = string.Empty;
            public string CaseName { get; set; } = string.Empty;
            public string CaseId { get; set; } = string.Empty;

            public string CaseDesc { get; set; } = string.Empty;
            public string SceneName { get; set; } = string.Empty;
        }

        private class TpsData
        {
            public double[] SuccessValues { get; set; } = [];
            public double[] FailedValues { get; set; } = [];
            public string[] TimeLabels { get; set; } = [];

            public int SuccessCount => SuccessValues.Length;
            public int FailedCount => FailedValues.Length;

            public static TpsData FromJObject(JObject jsonObject)
            {
                var successList = new List<double>();
                var failedList = new List<double>();
                var timeList = new List<string>();

                // 获取成功TPS数据
                if (jsonObject["Successful Transactions per Second"] is JArray successArray)
                {
                    foreach (var item in successArray)
                    {
                        if (item is JArray data && data.Count >= 2)
                        {
                            timeList.Add(FormatTimeLabel(data[0].ToString()));
                            successList.Add(Convert.ToDouble(data[1]));
                        }
                    }
                }

                // 获取失败TPS数据
                if (jsonObject["Failed Transactions per Second"] is JArray failedArray)
                {
                    foreach (var item in failedArray)
                    {
                        if (item is JArray data && data.Count >= 2)
                        {
                            failedList.Add(Convert.ToDouble(data[1]));
                        }
                    }
                }

                // 确保数据长度一致
                var minCount = Math.Min(successList.Count, failedList.Count);

                return new TpsData
                {
                    SuccessValues = [.. successList.Take(minCount)],
                    FailedValues = [.. failedList.Take(minCount)],
                    TimeLabels = [.. timeList.Take(minCount)]
                };
            }

            private static string FormatTimeLabel(string fullTime)
            {
                if (DateTime.TryParse(fullTime, out var dt))
                    return dt.ToString("HH:mm:ss");
                return fullTime;
            }
        }

        #endregion

        #region IDisposable

        public void Dispose()
        {
            if (_disposed) return;

            //_tokenLock?.Dispose();不要释放 _tokenLock
            _disposed = true;

            GC.SuppressFinalize(this);
        }

        #endregion
    }
}