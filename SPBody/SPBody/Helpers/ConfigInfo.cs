using DocumentFormat.OpenXml.Wordprocessing;
using Serilog;
using SPBody.Controllers;
using ILogger = Serilog.ILogger;

namespace SPBody.Helpers
{
    public class ConfigInfo
    {
        private static readonly ILogger _logger = Log.ForContext<EncryptionController>();
        static readonly string uidIniPath = Path.Combine(AppContext.BaseDirectory, "config", "uid.ini");
        static readonly string configIniPath = Path.Combine(AppContext.BaseDirectory, "config" , "config.ini");
        public static readonly string singleApiIniPath = Path.Combine(AppContext.BaseDirectory, "config" , "singleApi.ini");
        public static readonly string jmxScript = Path.Combine(AppContext.BaseDirectory, "script" , "temp.jmx");

        #region [getTicket]
        public static string GetTicketIp()
        {
            var ip = IniConfigHelper.GetValue(configIniPath, "getTicket", "ip");
            if (string.IsNullOrWhiteSpace(ip))
            {
                throw new FormatException($"GetTicket IP： '{ip}' 是空。");
            }
            _logger.Information($"GetTicket IP：{ip}");
            return ip;
        }
        public static string GetTicketPort()
        {
            var port = IniConfigHelper.GetValue(configIniPath, "getTicket", "port");
            if (string.IsNullOrWhiteSpace(port))
            {
                throw new FormatException($"GetTicket Port： '{port}' 是空。");
            }
            _logger.Information($"GetTicket Port：{port}");
            return port;
        }

        public static string GetTicketSm4Key()
        {
            var sm4Key = IniConfigHelper.GetValue(configIniPath, "getTicket", "sm4Key");
            if (string.IsNullOrWhiteSpace(sm4Key))
            {
                throw new FormatException($"GetTicket Sm4Key： '{sm4Key}' 是空。");
            }
            _logger.Information($"GetTicket Sm4Key：{sm4Key}");
            return sm4Key;
        }

        public static string GetTicketJypjKey()
        {
            var jypjKey = IniConfigHelper.GetValue(configIniPath, "getTicket", "jypjKey");
            if (string.IsNullOrWhiteSpace(jypjKey))
            {
                throw new FormatException($"GetTicket JypjKey： '{jypjKey}' 是空。");
            }
            _logger.Information($"GetTicket JypjKey：{jypjKey}");
            return jypjKey;
        }

        public static int GetTicketThreads()
        {
            var tktThreads = IniConfigHelper.GetValue(configIniPath, "getTicket", "tktThreads");
            bool isInt = Tools.CheckInt(tktThreads);
            if (!isInt)
            {
                throw new FormatException($"GetTicket TktThreads： '{tktThreads}' 不是数字。");
            }
            _logger.Information($"GetTicket TktThreads：{tktThreads}");
            return int.Parse(tktThreads);
        }
        public static int GetTicketEncThreads()
        {
            var encThreads = IniConfigHelper.GetValue(configIniPath, "getTicket", "encThreads");
            bool isInt = Tools.CheckInt(encThreads);
            if (!isInt)
            {
                throw new FormatException($"GetTicket EncThreads： '{encThreads}' 不是数字。");
            }
            _logger.Information($"GetTicket EncThreads：{encThreads}");
            return int.Parse(encThreads);
        }
        public static bool GetTicketDatSimplified()
        {
            var datSimplified = IniConfigHelper.GetValue(configIniPath, "getTicket", "datSimplified");
            bool result = true;
            if (!string.IsNullOrWhiteSpace(datSimplified) && datSimplified == "false")
            {
                return false;
            }
            _logger.Information($"GetTicket DatSimplified：{datSimplified}");
            return result;
        }
        #endregion

        #region [rangeUid]
        public static string JypjType()
        {
            var jypjType = IniConfigHelper.GetValue(configIniPath, "jypj", "type");
            _logger.Information($"Jypj Type：{jypjType}");
            return jypjType;
        }
        #endregion

        #region [grafana]
        //获取Grafana地址
        public static (string Ip, string Port, string Username, string Password) GetGrafanaConfig()
        {
            var ip = IniConfigHelper.GetValue(configIniPath, "grafana", "ip");
            var port = IniConfigHelper.GetValue(configIniPath, "grafana", "port");
            var username = IniConfigHelper.GetValue(configIniPath, "grafana", "username");
            var password = IniConfigHelper.GetValue(configIniPath, "grafana", "password");

            if (string.IsNullOrWhiteSpace(ip) || string.IsNullOrWhiteSpace(port) ||
                string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            {
                throw new Exception("Grafana配置不完整，请检查 ip/port/username/password 配置");
            }

            _logger.Information($"Grafana - Ip:{ip}, Port:{port}, Username:{username}, Password:{password}");
            return (ip, port, username, password);
        }

        //public static string GrafanaIp()
        //{
        //    var ip = IniConfigHelper.GetValue(configIniPath, "grafana", "ip");
        //    _logger.Information($"Grafana IP：{ip}");
        //    return ip;
        //}
        //public static string GrafanaPort()
        //{
        //    var port = IniConfigHelper.GetValue(configIniPath, "grafana", "port");
        //    _logger.Information($"Grafana Port：{port}");
        //    return port;
        //}
        //public static string GrafanaUname()
        //{
        //    var username = IniConfigHelper.GetValue(configIniPath, "grafana", "username");
        //    _logger.Information($"Grafana Username：{username}");
        //    return username;
        //}
        //public static string GrafanaPword()
        //{
        //    var password = IniConfigHelper.GetValue(configIniPath, "grafana", "password");
        //    _logger.Information($"Grafana Password：{password}");
        //    return password;
        //}
        #endregion

        #region [rangeUid]
        public static string RangeUid()
        {
            var uidList = IniConfigHelper.GetValue(configIniPath, "rangeUid", "uidList");
            _logger.Information($"Local UID List：{uidList}");
            return uidList;
        }
        #endregion

        #region [testServer]
        //获取testServer地址
        public static string TestServerIp()
        {
            var ip = IniConfigHelper.GetValue(configIniPath, "testServer", "ip");
            _logger.Information($"Grafana IP：{ip}");
            return ip;
        }
        public static string TestServerPort()
        {
            var port = IniConfigHelper.GetValue(configIniPath, "testServer", "port");
            _logger.Information($"Grafana Port：{port}");
            return port;
        }
        public static string TestServerUname()
        {
            var username = IniConfigHelper.GetValue(configIniPath, "testServer", "username");
            _logger.Information($"Grafana Username：{username}");
            return username;
        }
        public static string TestServerPword()
        {
            var password = IniConfigHelper.GetValue(configIniPath, "testServer", "password");
            _logger.Information($"Grafana Password：{password}");
            return password;
        }
        #endregion

        #region [mysql]
        public static string GetMysqlConfig()
        {
            var server = IniConfigHelper.GetValue(configIniPath, "mysql", "Server");
            var port = IniConfigHelper.GetValue(configIniPath, "mysql", "Port");
            var database = IniConfigHelper.GetValue(configIniPath, "mysql", "Database");
            var uid = IniConfigHelper.GetValue(configIniPath, "mysql", "Uid");
            var pwd = IniConfigHelper.GetValue(configIniPath, "mysql", "Pwd");
            _logger.Information($"MySQL - Server:{server}, Port:{port}, Database:{database}, User:{uid}, Password:{pwd}");
            string connectionString = $"Server={server};Port={port};Database={database};Uid={uid};Pwd={pwd};";
            return connectionString;
        }
        #endregion

        #region [influxDb]
        public static (string url,string database) GetInfluxDbConfig()
        {
            var ip = IniConfigHelper.GetValue(configIniPath, "influxDb", "ip");
            var port = IniConfigHelper.GetValue(configIniPath, "influxDb", "port");
            var database = IniConfigHelper.GetValue(configIniPath, "influxDb", "database");
            var url = $"http://{ip}:{port}";
            return (url, database);
        }
        #endregion

        #region [mock]
        public static bool TestMockEnabled()
        {
            var mockEnabled = IniConfigHelper.GetValue(configIniPath, "Mock", "testEnabled");
            if (bool.TryParse(mockEnabled, out var result))
            {
                _logger.Warning($"挡板状态：{result}");
                return result;
            }
            _logger.Warning($"挡板状态：{false}");
            return false;
        }
        public static bool PromMockEnabled()
        {
            var mockEnabled = IniConfigHelper.GetValue(configIniPath, "Mock", "promEnabled");
            if (bool.TryParse(mockEnabled, out var result))
            {
                _logger.Warning($"挡板状态：{result}");
                return result;
            }
            _logger.Warning($"挡板状态：{false}");
            return false;
        }
        public static bool CounterMockEnabled()
        {
            var mockEnabled = IniConfigHelper.GetValue(configIniPath, "Mock", "counterEnabled");
            if (bool.TryParse(mockEnabled, out var result))
            {
                _logger.Warning($"挡板状态：{result}");
                return result;
            }
            _logger.Warning($"挡板状态：{false}");
            return false;
        }
        #endregion
        #region [WeekdayLocked]
        public static bool WeekdayLocked()
        {
            var mockEnabled = IniConfigHelper.GetValue(configIniPath, "WeekdayLocked", "Enabled");
            if (bool.TryParse(mockEnabled, out var result))
            {
                _logger.Warning($"工作日锁：{result}");
                return result;
            }
            _logger.Warning($"工作日锁：{false}");
            return false;
        }
        #endregion

        #region [apiLog]
        public static bool LocalApiLogEnabled()
        {
            var enabled = IniConfigHelper.GetValue(configIniPath, "apiLog", "localEnabled");
            if (bool.TryParse(enabled, out var result))
            {
                return result;
            }
            return false;
        }

        public static bool TestApiLogEnabled()
        {
            var enabled = IniConfigHelper.GetValue(configIniPath, "apiLog", "testEnabled");
            if (bool.TryParse(enabled, out var result))
            {
                return result;
            }
            return false;
        }

        public static bool PromApiLogEnabled()
        {
            var enabled = IniConfigHelper.GetValue(configIniPath, "apiLog", "promEnabled");
            if (bool.TryParse(enabled, out var result))
            {
                return result;
            }
            return false;
        }
        #endregion


        #region Uid
        //获取UID
        public static string LocalUid(string ip)
        {
            if(string.IsNullOrEmpty(ip))
                return string.Empty;
            var uid = IniConfigHelper.GetValue(uidIniPath, ip, "uid");
            _logger.Information($"读取{ip}本地 UID：{uid}");
            return uid;
        }
        //获取OS
        public static string LocalOs(string ip)
        {
            if (string.IsNullOrEmpty(ip))
                return string.Empty;
            var os = IniConfigHelper.GetValue(uidIniPath, ip, "os");
            _logger.Information($"读取{ip}本地 OS：{os}");
            return os;
        }
        //写入UidOs
        public static void SetUidOs(string ip, string uid, string os)
        {
            IniConfigHelper.SetValue(uidIniPath, ip, "os", os);
            IniConfigHelper.SetValue(uidIniPath, ip, "uid", uid);
            _logger.Information($"Set IP：{ip}, UID：{uid}， OS：{os}");
        }
        #endregion


        #region Path
        public static string ImagesPath()
        {
            string baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
            string imagesPath = Path.Combine(baseDirectory, "picture");
            if (!Directory.Exists(imagesPath))
            {
                Directory.CreateDirectory(imagesPath);
            }
            return imagesPath;
        }
        public static string ReportPath()
        {
            string baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
            string imagesPath = Path.Combine(baseDirectory, "report");
            if (!Directory.Exists(imagesPath))
            {
                Directory.CreateDirectory(imagesPath);
            }
            return imagesPath;
        }
        public static string ParamsPath()
        {
            string baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
            string imagesPath = Path.Combine(baseDirectory, "params");
            if (!Directory.Exists(imagesPath))
            {
                Directory.CreateDirectory(imagesPath);
            }
            return imagesPath;
        }
        #endregion

        #region [singleApi]
        public static string GetApiUrl(string sceneName)
        {
            var apiUrl = IniConfigHelper.GetValue(singleApiIniPath, sceneName, "url");
            if (string.IsNullOrWhiteSpace(apiUrl))
            {
                return string.Empty;
            }
            return apiUrl;
        }
        public static string GetApiBody(string sceneName)
        {
            var apiBody = IniConfigHelper.GetValue(singleApiIniPath, sceneName, "body");
            if (string.IsNullOrWhiteSpace(apiBody))
            {
                return string.Empty;
            }
            return apiBody;
        }
        #endregion
    }
}