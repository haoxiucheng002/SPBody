using Microsoft.AspNetCore.Mvc;
using SPBody.Helpers;
using System.Text.Json.Serialization;

namespace SPBody.Models
{
    /// <summary>
    /// 业务状态码枚举
    /// </summary>
    public enum BusinessCode
    {
        /// <summary>成功</summary>
        Success = 200,

        /// <summary>参数错误</summary>
        BadRequest = 400,

        /// <summary>未授权</summary>
        Unauthorized = 401,

        /// <summary>禁止访问</summary>
        Forbidden = 403,

        /// <summary>资源不存在</summary>
        NotFound = 404,

        /// <summary>业务错误</summary>
        BusinessError = 410,

        /// <summary>系统错误</summary>
        SystemError = 500
    }

    /// <summary>
    /// 通用API响应结果（完整版）
    /// </summary>
    public class ApiResponse<T>
    {
        /// <summary>
        /// 是否成功
        /// </summary>
        public bool Success { get; set; } 

        /// <summary>
        /// 业务状态码
        /// </summary>
        public int Code { get; set; }

        /// <summary>
        /// 返回消息
        /// </summary>
        public string? Message { get; set; }

        /// <summary>
        /// 返回数据
        /// </summary>
        ///     
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public T? Data { get; set; }

        /// <summary>
        /// 成功响应（带数据）
        /// </summary>
        public static ApiResponse<T> Ok(T? data = default, string message = "成功")
        {
            var result = new ApiResponse<T>
            {
                Success = true,
                Code = (int)BusinessCode.Success,
                Message = message,
                Data = data
            };
            Tools.OutputResponseInfo(result);
            return result;
        }

        /// <summary>
        /// 错误响应
        /// </summary>
        public static ApiResponse<T> Fail(T? data, string message)
        {
            var result = new ApiResponse<T>
            {
                Success = false,
                Code = (int)BusinessCode.BusinessError,
                Message = message,
                Data = data
            };
            Tools.OutputResponseInfo(result);
            return result;
        }
    }

    /// <summary>
    /// 无数据响应结果
    /// </summary>
    public class ApiResponse : ApiResponse<object>
    {
        /// <summary>
        /// 成功响应
        /// </summary>
        public static ApiResponse Ok(string message = "成功")
        {
            var result = new ApiResponse
            {
                Success = true,
                Code = (int)BusinessCode.Success,
                Message = message
            };
            Tools.OutputResponseInfo(result);
            return result;
        }

        /// <summary>
        /// 错误响应
        /// </summary>
        public static ApiResponse Fail(string message)
        {
            var result = new ApiResponse
            {
                Success = false,
                Code = (int)BusinessCode.BusinessError,
                Message = message
            };
            Tools.OutputResponseInfo(result);
            return result;
        }

    }

    public static class ApiResponseExtensions
    {
        public static IActionResult ToActionResult<T>(this ApiResponse<T> response)
        {
            return new ObjectResult(response);
        }
    }
}
