using Serilog;
using SPBody.Controllers;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using ILogger = Serilog.ILogger;

namespace SPBody.Services
{
    public class HttpRequestService : IDisposable
    {
        private readonly HttpClient _httpClient;
        private static readonly ILogger _logger = Log.ForContext<HttpRequestService>();
        private const int DefaultTimeoutSeconds = 30;

        public HttpRequestService(IHttpClientFactory httpClientFactory)
        {
            _httpClient = httpClientFactory.CreateClient();
            _httpClient.Timeout = TimeSpan.FromSeconds(DefaultTimeoutSeconds);
        }

        #region 普米业务

        public async Task<string?> PromGetAsync(string url, string? cookie = null)
        {
            return await SendRequestAsync(url, HttpMethod.Get, cookie: cookie);
        }

        public async Task<string> PromPostAsync(string url, string postData, string? cookie = null)
        {
            return await SendRequestAsync(url, HttpMethod.Post, postData, cookie: cookie);
        }

        public async Task<string> PromGetCookieAsync(string url, string postData)
        {
            try
            {
                var content = new StringContent(postData, Encoding.UTF8, "application/json");
                var response = await _httpClient.PostAsync(url, content);

                if (response.StatusCode == System.Net.HttpStatusCode.OK)
                {
                    if (response.Headers.TryGetValues("Set-Cookie", out var cookieValues))
                    {
                        var setCookie = string.Join(";", cookieValues);
                        if (!string.IsNullOrEmpty(setCookie))
                        {
                            return setCookie.Split(';')[0];
                        }
                    }
                }

                _logger.Error("POST请求未成功: {StatusCode} - {Url}", response.StatusCode, url);
                return string.Empty;
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "POST请求获取Cookie失败: {Url}", url);
                return string.Empty;
                //throw new HttpRequestException($"获取Cookie失败: {ex.Message}", ex);
            }
        }

        #endregion

        #region 测试服务业务

        public async Task<string> TestServerPostAsync(HttpMethod method, string url, string? body = null, Action<HttpRequestMessage>? configureRequest = null)
        {
            return await SendRequestAsync(url, method, body, configureRequest);
        }

        public async Task<Stream?> TestServerGetImageAsync(string url, Action<HttpRequestMessage> configureRequest)
        {
            return await SendImageRequestAsync(url, HttpMethod.Get, configureRequest);
        }

        #endregion


        #region 加密结果验证
        public async Task<string> SingleBodyTestAsync(Action<HttpRequestMessage> configureRequest ,string url, string body)
        {
            return await SendRequestAsync(url, HttpMethod.Post, body, configureRequest);
        }
        #endregion

        #region 公共请求方法

        /// <summary>
        /// 核心请求方法 - 无Body
        /// </summary>
        private async Task<string> SendRequestAsync(string url, HttpMethod method,
            Action<HttpRequestMessage>? configureRequest = null, string? cookie = null)
        {
            return await SendRequestInternalAsync(url, method, null, configureRequest, cookie);
        }

        /// <summary>
        /// 核心请求方法 - 有Body
        /// </summary>
        private async Task<string> SendRequestAsync(string url, HttpMethod method, string? body,
            Action<HttpRequestMessage>? configureRequest = null, string? cookie = null)
        {
            return await SendRequestInternalAsync(url, method, body, configureRequest, cookie);
        }

        /// <summary>
        /// 内部核心请求方法 - 统一处理所有HTTP请求
        /// </summary>
        private async Task<string> SendRequestInternalAsync(string url, HttpMethod method, string? body = null,Action<HttpRequestMessage>? configureRequest = null, string? cookie = null, string contentType = "application/json")
        {
            // 参数验证
            if (string.IsNullOrWhiteSpace(url))
                throw new ArgumentException("URL不能为空", nameof(url));

            //LogRequestStart(method, url, body, cookie);

            try
            {
                SetCookie(cookie);

                using var request = new HttpRequestMessage(method, url);
                configureRequest?.Invoke(request);

                if (ShouldAddBody(method, body))
                {
                    request.Content = new StringContent(body!, Encoding.UTF8, contentType);
                }

                var response = await _httpClient.SendAsync(request);

                //LogResponseStatus(response.StatusCode, url);

                var responseBody = await response.Content.ReadAsStringAsync();
                
                if (!response.IsSuccessStatusCode)
                {
                    _logger.Warning("HTTP请求失败: {StatusCode} - {Url}", response.StatusCode, url);
                }

                return responseBody;
            }
            catch (HttpRequestException ex) when (ex.StatusCode.HasValue)
            {
                _logger.Error(ex, "HTTP请求失败 (HTTP {StatusCode}): {Url}", ex.StatusCode, url);
                return string.Empty;
                //throw;
            }
            catch (TaskCanceledException ex)
            {
                _logger.Error(ex, "HTTP请求超时: {Url}", url);
                //throw new TimeoutException($"请求超时 ({DefaultTimeoutSeconds}s): {url}", ex);
                return string.Empty;
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "HTTP请求异常: {Url}", url);
                //throw;
                return string.Empty;
            }
        }

        /// <summary>
        /// 图片请求方法
        /// </summary>
        private async Task<MemoryStream?> SendImageRequestAsync(string url, HttpMethod method,Action<HttpRequestMessage> configureRequest)
        {
            if (string.IsNullOrWhiteSpace(url))
                throw new ArgumentException("URL不能为空", nameof(url));

            _logger.Information("发送图片请求: {Method} {Url}", method, url);

            try
            {
                using var request = new HttpRequestMessage(method, url);
                configureRequest?.Invoke(request);

                var response = await _httpClient.SendAsync(request);

                _logger.Information("收到图片响应: {StatusCode} from {Url}", response.StatusCode, url);

                if (!response.IsSuccessStatusCode)
                {
                    var errorBody = await response.Content.ReadAsStringAsync();
                    _logger.Warning("获取图片失败: {Url}, StatusCode: {StatusCode} - {ErrorBody}", url, (int)response.StatusCode, errorBody);
                    return null;

                }

                var imageBytes = await response.Content.ReadAsByteArrayAsync();
                _logger.Information("成功获取图片，大小: {Size} bytes from {Url}", imageBytes.Length, url);
                return new MemoryStream(imageBytes) { Position = 0 };
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "图片请求异常: {Url}", url);
                return null;
            }
        }

        /// <summary>
        /// POST请求（获取完整响应头信息）- 新版
        /// </summary>
        public async Task<(string cookie, string date, string responseBody)> PostUrlAndGetHeadersAsync(string url, string postData, string? cookie = null)
        {
            return await PostRequestWithHeadersAsync(url, postData, cookie);
        }

        /// <summary>
        /// POST请求获取响应头信息（内部实现）
        /// </summary>
        private async Task<(string cookie, string date, string responseBody)> PostRequestWithHeadersAsync(string url, string postData, string? cookie = null)
        {
            _logger.Information("发送POST请求获取响应头: {Url}", url);

            try
            {
                SetCookie(cookie);

                var content = new StringContent(postData, Encoding.UTF8, "application/json");
                var response = await _httpClient.PostAsync(url, content);

                _logger.Information("收到响应: {StatusCode} from {Url}", response.StatusCode, url);

                var responseBody = await response.Content.ReadAsStringAsync();

                var cookieValue = ExtractHeaderValue(response.Headers, "Set-Cookie");
                var dateValue = ExtractHeaderValue(response.Headers, "Date");

                if (!response.IsSuccessStatusCode)
                {
                    throw new HttpRequestException(
                        $"HTTP请求失败:{url} {(int)response.StatusCode} {response.StatusCode} - {responseBody}",
                        null,
                        response.StatusCode);
                }

                return (cookieValue, dateValue, responseBody);
            }
            catch (HttpRequestException)
            {
                throw;
            }
            catch (TaskCanceledException ex)
            {
                _logger.Error(ex, "HTTP请求超时: {Url}", url);
                throw new TimeoutException($"请求超时: {url}", ex);
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "POST请求获取响应头失败: {Url}", url);
                throw;
            }
        }

        /// <summary>
        /// 通用请求方法（支持自定义请求配置）- 无Body
        /// </summary>
        public async Task<string> SendCustomRequestAsync(string url, HttpMethod method,
            Action<HttpRequestMessage>? configureRequest = null, string? cookie = null)
        {
            return await SendRequestAsync(url, method, configureRequest, cookie);
        }

        /// <summary>
        /// 通用请求方法（支持自定义请求配置）- 有Body
        /// </summary>
        public async Task<string> SendCustomRequestAsync(string url, HttpMethod method, string? body = null,
            Action<HttpRequestMessage>? configureRequest = null, string? cookie = null)
        {
            return await SendRequestAsync(url, method, body, configureRequest, cookie);
        }

        #endregion

        #region 辅助方法

        /// <summary>
        /// 设置 Cookie
        /// </summary>
        private void SetCookie(string? cookie)
        {
            if (!string.IsNullOrEmpty(cookie))
            {
                _httpClient.DefaultRequestHeaders.Remove("Cookie");
                _httpClient.DefaultRequestHeaders.Add("Cookie", cookie);
            }
        }

        /// <summary>
        /// 判断是否应该添加Body
        /// </summary>
        private static bool ShouldAddBody(HttpMethod method, string? body)
        {
            return !string.IsNullOrEmpty(body) && (method == HttpMethod.Post || method == HttpMethod.Put);
        }

        /// <summary>
        /// 提取Header值
        /// </summary>
        private static string ExtractHeaderValue(HttpResponseHeaders headers, string headerName)
        {
            if (headers.TryGetValues(headerName, out var values))
            {
                var joinedValue = string.Join(";", values);
                if (!string.IsNullOrEmpty(joinedValue) && headerName == "Set-Cookie")
                {
                    return joinedValue.Split(';')[0];
                }
                return joinedValue;
            }
            return string.Empty;
        }

        /// <summary>
        /// 记录请求开始日志
        /// </summary>
        //private static void LogRequestStart(HttpMethod method, string url, string? body, string? cookie)
        //{
        //    if (!string.IsNullOrEmpty(body))
        //    {
        //        _logger.Information("Sending {Method} request to {Url} with body: {Body} and cookie: {Cookie}", method, url, body, cookie);
        //    }
        //    else
        //    {
        //        _logger.Information("Sending {Method} request to {Url} with cookie: {Cookie}", method, url, cookie);
        //    }
        //}



        #endregion

        public void Dispose()
        {
            _httpClient?.Dispose();
            GC.SuppressFinalize(this);
        }
    }
}