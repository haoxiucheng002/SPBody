using Microsoft.AspNetCore.Mvc;
using Serilog;
using SPBody.Helpers;
using SPBody.Models;
using SPBody.Services;
using System.Collections.Concurrent;
using ILogger = Serilog.ILogger;

namespace SPBody.Controllers
{
    [ApiController]
    [Route("api/prometheus")]
    public class PrometheusController(PrometheusAPI prometheusAPI, LineImagesService chartService, IWebHostEnvironment env) : ControllerBase
    {
        private readonly PrometheusAPI _prometheusAPI = prometheusAPI;
        private static readonly ILogger _logger = Log.ForContext<EncryptionController>();

        private static readonly ConcurrentDictionary<string, int> _skipCount = new();
        //private static readonly int SkipTimes = 4; // 最大重试次数


        private readonly LineImagesService _chartService = chartService;
        private readonly IWebHostEnvironment _env = env;

        [HttpPost("system/status")]
        public async Task<IActionResult> GetSystemStatus([FromBody] string[] request)
        {
            Tools.OutputRequestInfo(Request, request);
            // 1. 验证模型（自动验证格式）
            if (!ModelState.IsValid)
            {
                _logger.Error("Model validation failed: {Errors}", ModelState);
                return ApiResponse.Fail(message: "Model validation failed").ToActionResult();
            }
            if(request == null || request.Length == 0)
            {
                _logger.Error("IP list is empty");
                return ApiResponse.Fail(message: "IP列表不能为空").ToActionResult();
            }
            long endTimestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            long startTimestamp = endTimestamp - 1 * 60000; // 获取最近 1 分钟的数据

            var response = await _prometheusAPI.GetPromStatusAsync(request, startTimestamp.ToString(), "now");
            if(response == null)
                return ApiResponse.Fail("JSON 数据是空").ToActionResult();

            return ApiResponse.Ok(data : response, message:"成功").ToActionResult();
        }

        [HttpPost("system/metrics")]
        //public async Task<IActionResult> GetSystemMetrics([FromBody] GetPromDataRequest request)
        public async Task<IActionResult> GetSystemMetrics([FromBody] GetPromDataRequest request)
        {
            Tools.OutputRequestInfo(Request, request);
            // 1. 验证模型（自动验证格式）
            if (!ModelState.IsValid)
            {
                var errorMessages = string.Join("; ", ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => e.ErrorMessage));
                _logger.Error("Model validation failed: {Errors}", errorMessages);
                return ApiResponse.Fail(errorMessages).ToActionResult();
            }

            // 2. 额外验证（可选）
            if (!request.IsValidTime())
            {
                _logger.Error("Invalid time format: StartTime={StartTime}, EndTime={EndTime}", request.StartTime, request.EndTime);
                return ApiResponse.Fail($"时间格式无效").ToActionResult();
            }

            var ip = request.MonitorIp;
            //int skip = _skipCount.GetValueOrDefault(ip, 0);

            //if (skip > 0)
            //{
            //    _logger.Warning($"IP {ip} 跳过本次调用，剩余跳过次数: {skip - 1}");
            //    _skipCount[ip] = skip - 1;
            //    return BadRequest(GetPromDataResponse.ErrorResult($"跳过本次调用，剩余跳过次数: {skip - 1}"));
            //}

            var startTimestamp = Tools.ToMillisecondsTimestamp(request.StartTime);
            var endTimestamp = "now";
            if (request.EndTime != endTimestamp)
            {
                endTimestamp = Tools.ToMillisecondsTimestamp(request.EndTime);
            }

            var response = await _prometheusAPI.GetArchiverPromDataAsync("", ip, startTimestamp, endTimestamp);
            if (response == null)
                return ApiResponse.Fail($"{ip} 未能获取数据，Prometheus API 调用失败 ").ToActionResult();
            if (!JsonHelper.IsValidJson(response.Data))
                return ApiResponse.Fail($"{ip} 获取到的数据不是有效的 JSON 格式").ToActionResult();
            var data = JsonHelper.DeserializeJson<object>(response.Data);
            return ApiResponse.Ok(data: data, message: $"成功获取 {ip} 的监控数据").ToActionResult();
        }

        [HttpPost("counter/speed")]
        public async Task<IActionResult> GetCounterSpeed([FromBody] GetCounterDataRequest request)
        {
            Tools.OutputRequestInfo(Request, request);
            // 1. 验证模型（自动验证格式）
            if (!ModelState.IsValid)
            {
                _logger.Error("Model validation failed: {Errors}", ModelState);
                return ApiResponse.Fail(message: "Model validation failed").ToActionResult();
            }

            // 2. 额外验证（可选）
            if (!request.IsValidTime())
            {
                _logger.Error("Invalid time format: StartTime={StartTime}, EndTime={EndTime}", request.StartTime, request.EndTime);
                return ApiResponse.Fail(message: $"时间格式无效").ToActionResult();
            }
            var counterTypeDic = new Dictionary<string, string>
            {
                ["jd1"] = "子系统-节点一",
                ["jd2"] = "子系统-节点二",
                ["jd3"] = "子系统-节点三",
                ["jd4"] = "子系统-节点四",
                ["jd5"] = "子系统-节点五",
                ["rzrq"] = "子系统-融资融券",
            };
            var node = counterTypeDic[request.CounterType];
            var startTimestamp = Tools.ToMillisecondsTimestamp(request.StartTime);
            var endTimestamp = "now";
            if (request.EndTime != endTimestamp)
            {
                endTimestamp = Tools.ToMillisecondsTimestamp(request.EndTime);
            }
            var response = await _prometheusAPI.GetArchiverCounterSpeedAsync(node, startTimestamp, endTimestamp);
            return ApiResponse.Ok(data: response, message: $"成功获取 {node} 的计数器速度数据").ToActionResult(); 
        }
    }
}
