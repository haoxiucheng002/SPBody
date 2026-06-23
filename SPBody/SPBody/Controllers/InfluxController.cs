using DocumentFormat.OpenXml.Office2016.Excel;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json.Linq;
using Org.BouncyCastle.Asn1.Ocsp;
using Serilog;
using SPBody.Helpers;
using SPBody.Models;
using SPBody.Services;
using System.Text.Json;
using System.Text.Json.Nodes;
using static SkiaSharp.HarfBuzz.SKShaper;
using static SPBody.Services.InfluxService;
using ILogger = Serilog.ILogger;

namespace SPBody.Controllers
{

    [ApiController]
    [Route("api/influx")]  // 路由
    public class InfluxController(InfluxService influxService) : ControllerBase
    {
        private readonly InfluxService _influxService = influxService;
        private static readonly ILogger _logger = Log.ForContext<TestServerAPI>();

        [HttpGet("tasks/realTimeData")]
        public async Task<IActionResult> RealTimeDataQuery([FromQuery] string taskId, [FromQuery] string type)
        {
            Tools.OutputRequestInfo(Request);
            if(string.IsNullOrEmpty(taskId) || string.IsNullOrEmpty(type)) {
                return ApiResponse.Fail("taskId或type不能为空").ToActionResult();
            }
            JsonNode? result;
            try
            {
                if (type == "times")
                {
                    result = await _influxService.GetTimesAsync(taskId);
                }
                else if (type == "count")
                {
                    result = await _influxService.GetCountAsync(taskId);
                }
                else if (type == "throughput")//总TPS
                {
                    result = await _influxService.GetThroughputAsync(taskId);
                }
                else if (type == "errorInfo")
                {
                    result = await _influxService.GetErrorInfoAsync(taskId);
                }
                else if (type == "totalTpsSplit")//成功失败TPS
                {
                    result = await _influxService.GetTotalTpsSplitAsync(taskId);
                }
                else if (type == "error")//错误TPS
                {
                    result = await _influxService.GetErrorAsync(taskId);
                }
                else if (type == "transactionTpsSplit")//全接口TPS
                {
                    result = await _influxService.GetTransactionTpsSplitAsync(taskId);
                }
                else
                {
                    return ApiResponse.Fail($"未匹配到有效类型：{type}").ToActionResult();
                }
                return ApiResponse.Ok(message: "成功", data: result).ToActionResult();

            }
            catch (Exception ex)
            {
                _logger.Error("查询TPS数据失败", ex.Message);
                return ApiResponse.Ok(message: "成功", data: new JsonObject()).ToActionResult();
            }
        }

        [HttpGet("agg/report")]
        public async Task<IActionResult> AggQuery([FromQuery] string taskId)
        {
            Tools.OutputRequestInfo(Request);
            try
            {
                var result = await _influxService.GetAggregatedDataAsync(taskId);
                return ApiResponse.Ok(message: "成功", data: result).ToActionResult();
            }
            catch (Exception ex)
            {
                _logger.Error("查询聚合数据失败", ex.Message);
                return ApiResponse.Ok(message: "成功", data: new List<InfluxAggData>()).ToActionResult();
            }

        }

        [HttpGet("debug")]
        public async Task<IActionResult> MixQuery([FromQuery] string taskId, [FromQuery] string select, [FromQuery] string? where, [FromQuery] string? group)
        {
            Tools.OutputRequestInfo(Request);
            JsonNode? result = await _influxService.GetMixAsync(taskId, select, where, group);
            return ApiResponse.Ok(message: "成功", data: result).ToActionResult();
        }
    }
}
