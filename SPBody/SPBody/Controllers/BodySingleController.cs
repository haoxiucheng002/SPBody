using DocumentFormat.OpenXml.Office2016.Excel;
using DocumentFormat.OpenXml.Office2021.MipLabelMetaData;
using InfluxDB.Client.Api.Client;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Org.BouncyCastle.Asn1.Ocsp;
using ScottPlot.Colormaps;
using Serilog;
using SPBody.Helpers;
using SPBody.Models;
using SPBody.Services;
using System.ComponentModel;
using System.Dynamic;
using System.Net.Sockets;
using System.Text;
using static SPBody.Helpers.EntityClass;
using ILogger = Serilog.ILogger;

namespace SPBody.Controllers
{
    [ApiController]
    [Route("api/enc/body")]  // 路由
    public class BodySingleController : ControllerBase
    {
        private static readonly ILogger _logger = Log.ForContext<BodySingleController>();
        private readonly HttpRequestService _httpRequestService;

        public BodySingleController(HttpRequestService httpRequestService)
        {
            _httpRequestService = httpRequestService ?? throw new ArgumentNullException(nameof(httpRequestService));
        }
        [HttpGet("genjmx")]
        public async Task<IActionResult> GetBodyInfo2Async([FromQuery] string sceneName)
        {
            Tools.OutputRequestInfo(Request);
            if (string.IsNullOrWhiteSpace(sceneName))
            {
                return ApiResponse.Fail("必填参数缺失：sceneName不能为空").ToActionResult();
            }

            try
            {
                var baseInfo = await GetBaseInfo(sceneName);
                var fileBytes = await JmxGenAsync(baseInfo);
                return File(fileBytes, "application/xml", baseInfo.JmxName);
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "生成JMX脚本失败");
                return ApiResponse.Fail(ex.Message).ToActionResult();
            }
        }

        #region 脚本生成
        // 生成JMX脚本
        private static async Task<byte[]> JmxGenAsync(BaseInfo baseInfo)
        {
            string jmxContent = System.IO.File.ReadAllText(ConfigInfo.jmxScript, Encoding.UTF8);
            var newApiData = await GetNewBodyAsync(baseInfo);
            var var_path = newApiData.Path;
            var var_body = newApiData.Body; 
            var var_appSign = newApiData.AppSign;
            var var_msgid = newApiData.Msgid;
            var var_http = "https";
            var var_ip = baseInfo.TicketIp;
            var var_port = baseInfo.TicketPort;
            var var_method = "POST";
            var var_application = "null";
            var var_eventTags = "null";
            jmxContent = jmxContent.Replace("var_path", var_path)
                                   .Replace("var_body", var_body)
                                   .Replace("var_appSign", var_appSign)
                                   .Replace("var_msgid", var_msgid)
                                   .Replace("var_http", var_http)
                                   .Replace("var_ip", var_ip)
                                   .Replace("var_port", var_port)
                                   .Replace("var_method", var_method)
                                   .Replace("var_application", var_application)
                                   .Replace("var_eventTags", var_eventTags)
                                   ;
            byte[] fileBytes = System.Text.Encoding.UTF8.GetBytes(jmxContent);
            return fileBytes;
        }
        private static async Task<NewApiData> GetNewBodyAsync(BaseInfo baseInfo)
        {
            string sm4Key = baseInfo.Sm4Key;
            string jypjKey = baseInfo.JypjKey;
            var sm4Ctx = SM4UTIL.Set_Encrypt_ECB_ctx(sm4Key);
            var apiUrl = baseInfo.ApiUrl;
            var apiBody = baseInfo.ApiBody;
            var f5Address = $"https://{baseInfo.TicketIp}:{baseInfo.TicketPort}";
            var agent = "ios-9.5.6.2";

            var _config = new BodyInfoRequestConfig
            {
                F5Address = f5Address,
                Khbz = JsonHelper.JsonGetValue("khbz", apiBody),
                Khdm = JsonHelper.JsonGetValue("khdm", apiBody),
                Jymm = JsonHelper.JsonGetValue("jymm", apiBody),
                Yybdm = JsonHelper.JsonGetValue("yybdm", apiBody),
                Gddm = JsonHelper.JsonGetValue("gddm", apiBody),
                Yhdm = JsonHelper.JsonGetValue("yhdm", apiBody),
                Jysdm = JsonHelper.JsonGetValue("jysdm", apiBody),
                Sm4Key = sm4Key,
                JypjKey = jypjKey,
                Agent = agent,
            };
            var encryptedFields = EncryptBasicFields(_config, sm4Ctx);
            var ticket = await GetTicketAsync(_config, encryptedFields, sm4Ctx);
            if (string.IsNullOrEmpty(ticket) || ticket.Contains('}'))
            {
                throw new Exception($"获取Ticket失败，返回内容：{ticket}");
            }

            var jypj = GetJypj(_config, ticket);
            var encResult = BuildEncryptedApiResponse(_config, apiUrl, apiBody, encryptedFields, jypj, ticket, sm4Ctx);
            _logger.Information($"生成JMX脚本 - " +
                $"Path: {encResult.Path}, " +
                $"Body: {encResult.Body1}, " +
                $"AppSign: {encResult.AppSign}, " +
                $"Msgid: {encResult.Msgid}, " +
                $"Agent: {encResult.Agent}, " +
                $"Ticket: {encResult.Ticket}, " +
                $"Jypj: {encResult.Jypj} " 
                );
            return new NewApiData
            {
                Path = encResult.Path,
                Body = encResult.Body1,
                AppSign = encResult.AppSign,
                Msgid = encResult.Msgid,
            };
        }
        private static async Task<BaseInfo> GetBaseInfo(string sceneName)
        {
            var apiUrl = ConfigInfo.GetApiUrl(sceneName);
            var apiBody = ConfigInfo.GetApiBody(sceneName);
            if(string.IsNullOrEmpty(apiUrl) || string.IsNullOrEmpty(apiBody))
            {
                List<string> sceneNameList = IniConfigHelper.GetSections(ConfigInfo.singleApiIniPath).ToList();
                throw new Exception($"此场景未找到，已有场景列表：{string.Join(", ", sceneNameList)}");
            }
            var ticketIp = ConfigInfo.GetTicketIp();
            var ticketPort = ConfigInfo.GetTicketPort();
            var sm4Key = ConfigInfo.GetTicketSm4Key();
            var jypjKey = ConfigInfo.GetTicketJypjKey();
            string jmxName = apiUrl.TrimStart('/').Replace('/', '_') + ".jmx";
            _logger.Information($"获取基础信息 - 场景: {sceneName}, " +
                $"TicketIP: {ticketIp}, " +
                $"TicketPort: {ticketPort}, " +
                $"SM4Key: {sm4Key}, " +
                $"JypjKey: {jypjKey}, " +
                $"JmxName: {jmxName}, " +
                $"ApiUrl: {apiUrl}, " +
                $"ApiBody: {apiBody}");
                
            return new BaseInfo
            {
                SceneName = sceneName,
                TicketIp = ticketIp,
                TicketPort = ticketPort,
                Sm4Key = sm4Key,
                JypjKey = jypjKey,
                ApiUrl = apiUrl,
                ApiBody = apiBody,
                JmxName = jmxName
            }; 
        }
        public class BaseInfo
        {
            public string SceneName { get; set; } = string.Empty;
            public string TicketIp { get; set; } = string.Empty;
            public string TicketPort { get; set; } = string.Empty;
            public string Sm4Key { get; set; } = string.Empty;
            public string JypjKey { get; set; } = string.Empty;
            public string ApiUrl { get; set; } = string.Empty;
            public string ApiBody { get; set; } = string.Empty;
            public string JmxName { get; set; } = string.Empty;

        }
        #endregion






        [HttpPost("GetBodyInfo")]
        public async Task<IActionResult> GetBodyInfoAsync([FromBody] GetBodyInfoRequest request)
        {
            Tools.OutputRequestInfo(Request,request);

            // 参数验证
            if (string.IsNullOrWhiteSpace(request?.SceneName))
            {
                return ApiResponse.Fail("必填参数缺失：sceneName不能为空").ToActionResult();
            }

            ApiResult apiResponse;
            try
            {

                var apiUrl = ConfigInfo.GetApiUrl(request.SceneName);
                var apiBody = ConfigInfo.GetApiBody(request.SceneName);

                var khbzd = JsonHelper.JsonGetValue("khbz", apiBody);
                var _config = new BodyInfoRequestConfig
                {
                    F5Address = request.F5Address,
                    Khbz = string.IsNullOrEmpty(request.Khbz) ? JsonHelper.JsonGetValue("khbz", apiBody) : request.Khbz,
                    Khdm = string.IsNullOrEmpty(request.Khdm) ? JsonHelper.JsonGetValue("khdm", apiBody) : request.Khdm,
                    Jymm = string.IsNullOrEmpty(request.Jymm) ? JsonHelper.JsonGetValue("jymm", apiBody) : request.Jymm,
                    Yybdm = string.IsNullOrEmpty(request.Yybdm) ? JsonHelper.JsonGetValue("yybdm", apiBody) : request.Yybdm,
                    Gddm = string.IsNullOrEmpty(request.Gddm) ? JsonHelper.JsonGetValue("gddm", apiBody) : request.Gddm,
                    Yhdm = string.IsNullOrEmpty(request.Yhdm) ? JsonHelper.JsonGetValue("yhdm", apiBody) : request.Yhdm,
                    Jysdm = string.IsNullOrEmpty(request.Jysdm) ? JsonHelper.JsonGetValue("jysdm", apiBody) : request.Jysdm,
                    Sm4Key = request.Sm4Key,
                    JypjKey = request.JypjKey,
                    Agent = request.Agent,
                };
                _logger.Information($"khbz:{_config.Khbz}, khdm:{_config.Khdm}, jymm:{_config.Jymm}, yybdm:{_config.Yybdm}, gddm:{_config.Gddm}, yhdm:{_config.Yhdm}, jysdm:{_config.Jysdm}, sm4Key:{_config.Sm4Key}, jypjKey:{_config.JypjKey}, agent:{_config.Agent}");

                var sm4Ctx = SM4UTIL.Set_Encrypt_ECB_ctx(_config.Sm4Key);

                // 1. 加密基本字段
                var encryptedFields = EncryptBasicFields(_config, sm4Ctx);

                // 2. 获取Ticket
                var ticket = await GetTicketAsync(_config, encryptedFields, sm4Ctx);

                // 3. 获取Jypj
                var jypj = GetJypj(_config, ticket, request.NullTicket);

                // 4. 构造加密请求体
                apiResponse = BuildEncryptedApiResponse(_config, apiUrl, apiBody, encryptedFields, jypj, ticket, sm4Ctx);
                apiResponse.Agent = request.Agent;

                // 5. 测试验证
                var headers = CreateAuthRequestConfigure(apiResponse.AppSign, apiResponse.Msgid, request.Agent, request.Host);
                var apiAddress = $"{request.F5Address}{apiUrl}";
                var apiTestResult = await _httpRequestService.SingleBodyTestAsync(headers, apiAddress, apiResponse.Body1.ToString());
                apiResponse.TestResult = apiTestResult;
            }
            catch (Exception ex)
            {
                return ApiResponse.Fail(ex.Message).ToActionResult();
            }

            return ApiResponse.Ok(data: apiResponse, message: "加密成功").ToActionResult();
        }

        // 主接口 - 协调各步骤
        [HttpGet("GetBodyInfoBak")]
        public async Task<IActionResult> GetBodyInfoAsync(
                //[FromQuery] string f5Address = "https://sjzqshlt.csc108.com:9801",
                [FromQuery] string f5Address = "https://36.112.69.111:9902",
                [FromQuery] string apiPath = "/api/trade/ptjy/ptyw/cccx",
                [FromQuery] string khbz = "7290342535",
                [FromQuery] string khdm = "111900330419",
                [FromQuery] string jymm = "123321",
                [FromQuery] string yybdm = "3002",
                [FromQuery] string gddm = "A429505977",
                [FromQuery] string yhdm = "",
                [FromQuery] string jysdm = "1",
                [FromQuery] string agent = "ios-9.5.1.2",
                [FromQuery] string host = "sjzqshlt.csc108.com",
                [FromQuery] string sm4Key = "Rhxx82wnskR7iQSG",
                [FromQuery] string jypjKey = "JypjOnlinePasswd",
                [FromQuery] bool nullTicket = false
            )
        {
            Tools.OutputRequestInfo(Request);
            if (string.IsNullOrWhiteSpace(apiPath))
            { 
                return ApiResponse.Fail("必填参数缺失：apiPath不能为空").ToActionResult();//SingleBodyTestAsync
            }
            // 参数验证
            if (string.IsNullOrWhiteSpace(khbz) || string.IsNullOrWhiteSpace(khdm) || string.IsNullOrWhiteSpace(jymm))
            {
                return ApiResponse.Fail("必填参数缺失：khbz、khdm、jymm不能为空").ToActionResult();
            }
            var _config = new BodyInfoRequestConfig
            {
                F5Address = f5Address,
                Khbz = khbz,
                Khdm = khdm,
                Jymm = jymm,
                Yybdm = yybdm,
                Gddm = gddm,
                Yhdm = yhdm,
                Jysdm = jysdm,
                Sm4Key = sm4Key,
                JypjKey = jypjKey,
                Agent = agent,
            };

            ApiResult apiResponse;
            try
            {
                var apiBody = ConfigInfo.GetApiBody(apiPath);
                var sm4Ctx = SM4UTIL.Set_Encrypt_ECB_ctx(_config.Sm4Key);

                // 1. 加密基本字段
                var encryptedFields = EncryptBasicFields(_config,sm4Ctx);

                // 2. 获取Ticket
                var ticket = await GetTicketAsync(_config, encryptedFields, sm4Ctx);

                // 3. 获取Jypj
                var jypj = GetJypj(_config, ticket, nullTicket);

                // 4. 构造加密请求体
                apiResponse = BuildEncryptedApiResponse(_config, apiPath, apiBody, encryptedFields, jypj, ticket, sm4Ctx);
                apiResponse.Agent = agent;

                // 5. 测试验证
                var headers = CreateAuthRequestConfigure(apiResponse.AppSign, apiResponse.Msgid, agent, host);
                var apiUrl = $"{f5Address}{apiPath}";
                var apiTestResult = await _httpRequestService.SingleBodyTestAsync(headers, apiUrl, apiResponse.Body1.ToString());
                apiResponse.TestResult = apiTestResult;

            }
            catch (Exception ex)
            {
                return ApiResponse.Fail(ex.Message).ToActionResult();
            }
            return ApiResponse.Ok(data: apiResponse, message: "加密成功").ToActionResult();
        }

        // 方法1: 加密基础字段
        private static EncryptedFieldsResult EncryptBasicFields(BodyInfoRequestConfig  _config, SM4_Context sm4Ctx)
        {
            return new EncryptedFieldsResult
            {
                Khbz_c = SM4UTIL.Encrypt_ECB2(_config.Khbz, sm4Ctx),
                Khdm_c = SM4UTIL.Encrypt_ECB2(_config.Khdm, sm4Ctx),
                Jymm_c = SM4UTIL.Encrypt_ECB2(_config.Jymm, sm4Ctx)
            };
        }
        // 方法2: 获取Ticket
        private static async Task<string> GetTicketAsync(BodyInfoRequestConfig _config, EncryptedFieldsResult encryptedFields, SM4_Context sm4Ctx)
        {
            const string ticketPath  = "/api/trade/ptjy/zhyw/hqpj";
            // 构造明文Body
            string ticketPlaintextBody = BodyFieldReplace.BuildHqpjBody(_config.Khbz, _config.Jymm, _config.Khdm, _config.Yybdm);
            _logger.Warning($"GetTicket Body : {ticketPlaintextBody}");
            // 加密Body
            string encryptedBody = SM4UTIL.Encrypt_ECB(ticketPlaintextBody, sm4Ctx);
            string finalBody = $"{{\"cTxt\":\"{encryptedBody}\"}}";

            // 生成请求标识
            string msgid = Guid.NewGuid().ToString("D").ToUpper();
            string appsign = SM4UTIL.GenerateAppSign(ticketPath, msgid, finalBody);

            // 构造请求URI
            string requestUri = $"{_config.F5Address}{ticketPath}";

            // 构造请求数据
            var requestData = new GetTicketRequestData
            {
                Appsign = appsign,
                Msgid = msgid,
                Agent = _config.Agent,
                Body = finalBody,
                Khbz = _config.Khbz,
                Jymm = _config.Jymm,
                Khdm = _config.Khdm,
                Gddm = _config.Gddm,
                Yybdm = _config.Yybdm,
                Jysdm = _config.Jysdm,
                Yhdm = _config.Yhdm,
                Khbz_c = encryptedFields.Khbz_c,
                Jymm_c = encryptedFields.Jymm_c,
                Khdm_c = encryptedFields.Khdm_c
            };
            var result = await TicketRequestProcessor.ProcessRequestAsync(requestData, requestUri);
            return result;
        }

        // 方法3: 获取Jypj
        private static string GetJypj(BodyInfoRequestConfig _config, string ticket, bool nullTicket = false)
        {
            const string ExpireSeconds = "86400";
            string lastTicket = nullTicket ? "" : ticket;
            string jypj = Protobuf.ProtobufSm4Base64(_config.JypjKey, _config.Khbz, _config.Khdm, _config.Jymm, ExpireSeconds, lastTicket)[1];
            return jypj;
        }

        // 方法4: 构造加密的API响应体
        private static ApiResult BuildEncryptedApiResponse(
            BodyInfoRequestConfig _config,
            string apiPath,
            string apiBody,
            EncryptedFieldsResult encryptedFields,
            string jypj,
            string ticket,
            SM4_Context sm4Ctx)
        {
            // 构造请求行数据
            var accountDict = new Dictionary<string, string>
            {
                ["khbz"] = encryptedFields.Khbz_c,
                ["khdm"] = encryptedFields.Khdm_c,
                ["jymm"] = encryptedFields.Jymm_c,
                ["gddm"] = _config.Gddm,
                ["yybdm"] = _config.Yybdm,
                ["jysdm"] = _config.Jysdm,
                ["yhdm"] = _config.Yhdm,
                ["jypj"] = jypj,
                ["khdbbh"] = "9.5.6.2",
                ["mmjmlx"] = "1"
            };
            

            // 加密Body
            //string apiPlaintextBody = BodyFieldReplace.ApiBody(apiBody, accountInfo);



            var jsonObj = JsonHelper.TryParseToJObject(apiBody);

            if (jsonObj == null)
                throw new Exception($"{apiPath} API Body不是有效的JSON格式");

            if (!jsonObj.ContainsKey("jypj"))
            {
                jsonObj["jypj"] = ""; 
            }

            foreach (var kvp in accountDict)
            {
                if (jsonObj[kvp.Key] != null)
                {
                    jsonObj[kvp.Key] = kvp.Value;
                }
            }

            string apiPlaintextBody = jsonObj.ToString(Formatting.None);

            //更新"userid":"Z-29783620"
            if (apiPath == "/api/trade/ptjy/swtzdl/swtzrzwc")
            {
                apiPlaintextBody = JsonHelper.JsonSetValueByPath("$.rzsj.ifaa.userid", apiPlaintextBody, $"Z-{_config.Khbz}");
            }

            string apiEncryptedBody = SM4UTIL.Encrypt_ECB2(apiPlaintextBody, sm4Ctx);
            string ciphertextBody = $"{{\"cTxt\":\"{apiEncryptedBody}\"}}";

            // 生成新的请求标识
            string msgid = Guid.NewGuid().ToString("D").ToUpper();
            string appsign = SM4UTIL.GenerateAppSign(apiPath, msgid, ciphertextBody);
            // var dd = JObject.Parse(apiEncryptedBody);

            return new ApiResult
            {
                Path = apiPath,
                Body0 = apiPlaintextBody,
                Body1 = ciphertextBody,
                Msgid = msgid,
                AppSign = appsign,
                Jypj = jypj,
                Ticket = ticket
            };
        }
        private static Action<HttpRequestMessage> CreateAuthRequestConfigure(string appsign, string msgid, string agent, string host)
        {
            return req =>
            {
                if (!string.IsNullOrWhiteSpace(appsign))
                {
                    req.Headers.Add("appSign", appsign);
                    req.Headers.Add("msgid", msgid);
                    req.Headers.Add("agent", agent);
                    req.Headers.Host = host;
                }
            };
        }

        /// <summary>
        /// 获取Body信息请求参数
        /// </summary>
        public class GetBodyInfoRequest
        {
            /// <summary>
            /// F5地址
            /// </summary>
            [DefaultValue("https://10.254.241.57:9902")]
            public string F5Address { get; set; } = "https://10.254.241.57:9902";

            /// <summary>
            /// API路径
            /// </summary>
            // public string ApiPath { get; set; } = "";
            public string SceneName { get; set; } = "";

            /// <summary>
            /// 客户标识
            /// </summary>
            public string Khbz { get; set; } = "";

            /// <summary>
            /// 客户代码
            /// </summary>
            public string Khdm { get; set; } = "";

            /// <summary>
            /// 交易密码
            /// </summary>
            [DefaultValue("123321")]
            public string Jymm { get; set; } = "123321";

            /// <summary>
            /// 营业部代码
            /// </summary>
            public string Yybdm { get; set; } = "";

            /// <summary>
            /// 股东代码
            /// </summary>
            public string Gddm { get; set; } = "";

            /// <summary>
            /// 银行代码
            /// </summary>
            public string Yhdm { get; set; } = "";

            /// <summary>
            /// 交易所代码
            /// </summary>
            public string Jysdm { get; set; } = "";

            /// <summary>
            /// 代理标识
            /// </summary>
            [DefaultValue("ios-9.5.6.2")]
            public string Agent { get; set; } = "ios-9.5.6.2";

            /// <summary>
            /// 主机地址
            /// </summary>
            [DefaultValue("sjzqshlt.csc108.com")]

            public string Host { get; set; } = "sjzqshlt.csc108.com";

            /// <summary>
            /// SM4密钥
            /// </summary>
            [DefaultValue("5fG8h3J7k1Lm4PX1")]
            public string Sm4Key { get; set; } = "5fG8h3J7k1Lm4PX1";

            /// <summary>
            /// Jypj密钥
            /// </summary>
            [DefaultValue("JypjTestPassword")]
            public string JypjKey { get; set; } = "JypjTestPassword";

            /// <summary>
            /// 是否使用空Ticket
            /// </summary>
            public bool NullTicket { get; set; } = false;
        }
        // 接口返回结果
        public class ApiResult
        {
            public string Path { get; set; } = string.Empty;
            public string Agent { get; set; } = string.Empty;
            public string Msgid { get; set; } = string.Empty;
            public string AppSign { get; set; } = string.Empty;
            public string Jypj { get; set; } = string.Empty;
            public string Ticket { get; set; } = string.Empty;
            public string Body0 { get; set; } = string.Empty;
            public string Body1 { get; set; } = string.Empty;
            public string? TestResult { get; set; }
        }

        public class BodyInfoRequestConfig
        {
            public string F5Address { get; set; } = string.Empty;
            public string Khbz { get; set; } = string.Empty;
            public string Khdm { get; set; } = string.Empty;
            public string Jymm { get; set; } = string.Empty;
            public string Yybdm { get; set; } = string.Empty;
            public string Gddm { get; set; } = string.Empty;
            public string Yhdm { get; set; } = string.Empty;
            public string Jysdm { get; set; } = string.Empty;
            public string Sm4Key { get; set; } = string.Empty;
            public string JypjKey { get; set; } = string.Empty;
            public string Agent { get; set; } = string.Empty;
        }

        public class EncryptedFieldsResult
        {
            public string Khbz_c { get; set; } = string.Empty;
            public string Khdm_c { get; set; } = string.Empty;
            public string Jymm_c { get; set; } = string.Empty;
        }

        public class SwitchAccountData
        {
            public string Khbz { get; set; } = "";
            public string Jymm { get; set; } = "";
            public string Khdm { get; set; } = "";
            public string Gddm { get; set; } = "";
            public string Yybdm { get; set; } = "";
            public string Jysdm { get; set; } = "";
            public string Yhdm { get; set; } = "";
            public string Jypj { get; set; } = "";
        }


        public class NewApiData
        {
            public string Path { get; set; } = "";
            public string Body { get; set; } = "";
            public string AppSign { get; set; } = "";
            public string Msgid { get; set; } = "";
        }
    }
}