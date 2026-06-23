using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace SPBody.Models
{

    public class LogsEncryptRequest
    {

        [Required(ErrorMessage = "是否使用缓存文件不能为空")]
        [DefaultValue(true)]
        public required bool UseCache { get; set; }

        [Required(ErrorMessage = "输出文件数量不能为空")]
        [DefaultValue(10)]
        public required int OutputFiles { get; set; }
    }

    public class BodyEncryptRequest
    {
        [Required(ErrorMessage = "获取票据包体类型不能为空")]
        [AllowedValues("ciphertext", "plaintext")]
        [DefaultValue("ciphertext")]
        public required string GetTicketBodyType { get; set; }                    

        [Required(ErrorMessage = "最终包体类型不能为空")]
        [AllowedValues("ciphertext", "plaintext", "all")]
        [DefaultValue("ciphertext")]
        public required string FinalBodyType { get; set; }

        [Required(ErrorMessage = "是否使用缓存文件不能为空")]
        [DefaultValue(true)]
        public required bool UseCache { get; set; }

        [Required(ErrorMessage = "用例名称不能为空")]
        [DefaultValue("top37")]
        public required string CaseName { get; set; }
    }

    public class BodyEncryptSingleRequest
    {
        [Required(ErrorMessage = "密钥不能为空")]
        [StringLength(16, MinimumLength = 16, ErrorMessage = "密钥长度不满足16位")]
        [DefaultValue("string")]
        public required string SecretKey { get; set; }

        [Required(ErrorMessage = "body字段不能为空")]
        public required string Body { get; set; }

        [Required(ErrorMessage = "uri字段不能为空")]
        public required string Uri { get; set; }
    }

    public class BodyDecryptSingleRequest
    {
        [Required(ErrorMessage = "密文内容不能为空")]
        public required string CipherText { get; set; }

        [Required(ErrorMessage = "密钥不能为空")]
        [StringLength(16, MinimumLength = 16, ErrorMessage = "密钥长度不满足16位")]
        [DefaultValue("string")]
        public required string SecretKey { get; set; }
    }

}
