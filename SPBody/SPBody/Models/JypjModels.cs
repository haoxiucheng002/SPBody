using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace SPBody.Models
{
    public class JypjEncryptRequest
    {
        [Required(ErrorMessage = "密钥不能为空")]
        [StringLength(16, MinimumLength = 16, ErrorMessage = "密钥长度不满足16位")]
        [DefaultValue("string")]
        public required string SecretKey { get; set; }

        [Required(ErrorMessage = "资金账号不能为空")]
        public required string Khbz { get; set; }
        [Required(ErrorMessage = "客户代码不能为空")]
        public required string Khdm { get; set; }
        [Required(ErrorMessage = "交易密码不能为空")]
        public required string Jymm { get; set; }

        [Required(ErrorMessage = "持续时间不能为空")]
        public string Duration { get; set; } = string.Empty;

        public string Ticket { get; set; } = string.Empty;

        /// <summary>
        /// 验证Duration参数是否能转为整数
        /// </summary>
        /// <returns>验证结果（true=合法，false=非法）</returns>
        public bool IsDurationValidNumber()
        {
            // 整数类型转换验证
            return int.TryParse(Duration, out _);
        }
    }
    public class JypjDecryptRequest
    {
        [Required(ErrorMessage = "密文内容不能为空")]
        public required string CipherText { get; set; }

        [Required(ErrorMessage = "密钥不能为空")]
        [StringLength(16, MinimumLength = 16, ErrorMessage = "密钥长度不满足16位")]
        [DefaultValue("string")]
        public required string SecretKey { get; set; }
    }
}
