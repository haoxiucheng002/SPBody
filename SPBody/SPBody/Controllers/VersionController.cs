using Microsoft.AspNetCore.Mvc;
using Org.BouncyCastle.Asn1.Ocsp;
using Serilog;
using Serilog.Core;
using SPBody.Helpers;
using SPBody.Models;
using SPBody.Services;
using ILogger = Serilog.ILogger;

namespace SPBody.Controllers
{
    [Route("api/system/version")]
    [ApiController]
    public class VersionController : ControllerBase
    {
        private readonly VersionService _versionService;
        private static readonly ILogger _logger = Log.ForContext<EncryptionController>();

        public VersionController()
        {
            _versionService = new VersionService();
        }

        [HttpGet("info")]
        public IActionResult GetLatestVersion()
        {
            Tools.OutputRequestInfo(Request);
            try
            {
                var versions = _versionService.GetAllVersions();
                var latest = versions.FirstOrDefault();

                if (latest == null)
                {
                    return ApiResponse.Fail($"暂无版本信息").ToActionResult();

                }
                return ApiResponse.Ok(data: new
                {
                    latest.Id,
                    latest.Version,
                    latest.ReleaseDate,
                    latest.Description,
                    latest.NewFeatures,
                    latest.BugFixes
                }).ToActionResult();
            }
            catch (Exception ex)
            {
                return ApiResponse.Fail($"获取版本号失败：{ex.Message}").ToActionResult();
            }
        }
    }
}
