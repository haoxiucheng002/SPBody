using Microsoft.AspNetCore.Mvc;
using Serilog;
using SPBody.Helpers;
using SPBody.Models;
using System.Text.RegularExpressions;
using ILogger = Serilog.ILogger;

namespace SPBody.Controllers
{
    [ApiController]
    [Route("api/[controller]")]  // 路由
    public class JypjController : ControllerBase
    {
        private static readonly ILogger _logger = Log.ForContext<JypjController>();

        [HttpPost("encrypt")]
        [ApiExplorerSettings(IgnoreApi = true)]//隐藏Api
        public IActionResult Encrypt([FromBody] JypjEncryptRequest request)
        {
            Tools.OutputRequestInfo(Request, request);
            try
            {
                // 1. 基础验证
                if (!request.IsDurationValidNumber())
                {
                    return ApiResponse.Fail(message: "持续时间不是整数").ToActionResult();
                }
                // 2. 直接调用Helpers中的工具类
                string encryptedText = Protobuf.ProtobufSm4Base64(request.SecretKey, request.Khbz, request.Khdm, request.Jymm, request.Duration, request.Ticket)[1]; 

                // 3. 返回结果
                return ApiResponse.Ok(message:"加密成功", data: encryptedText).ToActionResult();
            }
            catch (Exception ex)
            {
                // 直接捕获异常并返回
                return ApiResponse.Fail(message: $"加密失败: {ex.Message}").ToActionResult();
            }
        }
        /// <summary>
        /// 交易票据解密
        /// </summary>
        [HttpPost("decrypt")]
        [ApiExplorerSettings(IgnoreApi = true)]//隐藏Api
        public IActionResult Decrypt([FromBody] JypjDecryptRequest request)
        {
            Tools.OutputRequestInfo(Request, request);
            try
            {
                // 2. 直接调用Helpers中的工具类
                var decryptedTexts = Protobuf.Base64Sm4Protobuf(request.SecretKey, request.CipherText);

                var decryptedData = Regex.Replace(decryptedTexts[6], @"\s+", "");

                // 3. 返回结果
                return ApiResponse.Ok(message: "解密成功", data: decryptedData).ToActionResult();
            }
            catch (Exception ex)
            {
                // 直接捕获异常并返回
                return ApiResponse.Fail(message: $"解密失败: {ex.Message}").ToActionResult(); 
            }
        }
    }
}