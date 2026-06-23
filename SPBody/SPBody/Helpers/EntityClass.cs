using Newtonsoft.Json;

namespace SPBody.Helpers
{
    public class EntityClass
    {
        public class ParameterFileConfig
        {
            public string Khbz { get; set; } = "";
            public string Jymm { get; set; } = "";
            public string Khdm { get; set; } = "";
            public string Gddm { get; set; } = "";
            public string Yybdm { get; set; } = "";
            public string Jysdm { get; set; } = "";
            public string Yhdm { get; set; } = "";
            public string Khbz_c { get; set; } = "";
            public string Jymm_c { get; set; } = "";
            public string Khdm_c { get; set; } = "";
        }
        public class GetTicketRequestData : ParameterFileConfig
        {
            public required string Msgid { get; set; }
            public required string Appsign { get; set; }
            public required string Agent { get; set; }
            public required string Body { get; set; }

        }
        public class ApiRequestData
        {
            public required string Khbz { get; set; }
            public required string Yybdm { get; set; }
            public required string Jypj { get; set; }
            public required string Body0 { get; set; }
            public required string Body1 { get; set; }
            public required string Msgid { get; set; }
            public required string Appsign { get; set; }
        }
        public class ResponseResult : ParameterFileConfig
        {
            public bool? IsSuccess { get; set; }
            public string Ticket { get; set; } = "";
            public string Jypj { get; set; } = "";
        }
        public class InterfaceFileConfig
        {
            public required string Path { get; set; }
            public required string Body { get; set; }
            public string? JypjType { get; set; }
            public int BeginParamIdx { get; set; }
            public int EndParamIdx { get; set; }
        }
        public class AggProperties
        {
            [JsonProperty("jmeterScenario")]
            public int JmeterScenario { get; set; }

            [JsonProperty(nameof(Label))]
            public string Label { get; set; } = string.Empty;

            [JsonProperty(nameof(Average))]
            public int Average { get; set; }

            [JsonProperty(nameof(Median))]
            public int Median { get; set; }

            [JsonProperty(nameof(Throughput))]
            public int Throughput { get; set; }

            [JsonProperty("Sent KB/sec")]
            public int SentKbPerSec { get; set; }

            [JsonProperty("# Samples")]
            public int Samples { get; set; }

            [JsonProperty(nameof(Maximum))]
            public int Maximum { get; set; }

            [JsonProperty(nameof(Min))]
            public int Min { get; set; }

            [JsonProperty("application")]
            public string Application { get; set; } = string.Empty;

            [JsonProperty("caseName")]
            public string CaseName { get; set; } = string.Empty;

            [JsonProperty("jmeterCase")]
            public int JmeterCase { get; set; }

            [JsonProperty("Received KB/sec")]
            public int ReceivedKbPerSec { get; set; }

            [JsonProperty("95% Line")]
            public int Line95Percent { get; set; }

            [JsonProperty("Error %")]
            public string ErrorPercent { get; set; } = string.Empty;

            [JsonProperty("projectName")]
            public string ProjectName { get; set; } = string.Empty;

            [JsonProperty("projectId")]
            public int ProjectId { get; set; }

            [JsonProperty("scenarioName")]
            public string ScenarioName { get; set; } = string.Empty;

            [JsonProperty("90% Line")]
            public int Line90Percent { get; set; }

            [JsonProperty("99% Line")]
            public int Line99Percent { get; set; }
        }

    }
}
