using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Serilog;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SPBody.Controllers;
using SPBody.Helpers;
using SPBody.Models;
using System.Net;
using System.Text.Json.Nodes;
using ILogger = Serilog.ILogger;
using Paragraph = DocumentFormat.OpenXml.Wordprocessing.Paragraph;
using Path = System.IO.Path;

namespace SPBody.Services
{
    public class ReportService(TestServerAPI testServerAPI, PrometheusAPI prometheusAPI, InfluxService influxService) : WordApi
    {
        private readonly ILogger _logger = Log.ForContext<ReportService>();
        private readonly TestServerAPI _testServerAPI = testServerAPI;
        private readonly PrometheusAPI _prometheusAPI = prometheusAPI;
        private readonly InfluxService _influxService = influxService;

        private List<string>? ProjectPressMachineList;
        private Dictionary<string, Dictionary<string, SortedList<int, string>>>? ImagesRepositoryDic;
        private CancellationTokenSource? _cancellationTokenSource;

        public async Task MainAsync(string reportId, string? planId, List<TaskInfo> taskInfoDic, CancellationToken cancellationToken = default)
        {
            _cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var token = _cancellationTokenSource.Token;
            try
            {
                var reportTask = ReportTaskStorage.Get(reportId);
                reportTask!.Status = "processing";
                ReportTaskStorage.Update(reportId, reportTask);

                await Tools.DeleteAllFilesAsync(ConfigInfo.ImagesPath());
                ProjectPressMachineList = [];
                ImagesRepositoryDic = [];


                /*生成链路图*/
                await GenerateLinkImageAsync(planId);

                /*生成链路IP*/
                var linkIpList = await _testServerAPI.GetLinkIpList(planId);

                var caseDescDic = new Dictionary<string, string[]>();
                var sceneDescList = new List<string[]>();

                var testVersion = await _testServerAPI.GetTestVersionAsync(planId);
                var tester = await _testServerAPI.GetTesterAsync(planId);

                Dictionary<string, string> sceneLastVersion = [];
                Dictionary<string, string> sceneLastTps = [];


                foreach (var taskInfo in taskInfoDic)
                {
                    token.ThrowIfCancellationRequested();
                    var taskid = taskInfo.TaskId;
                    var nodeList = taskInfo.CounterType;
                    var sceneId = await _testServerAPI.GetSceneIdAsync(taskid);
                    //var sceneId = "585";
                    var projectCaseNameDic = await _testServerAPI.GetProjectCaseNameAsync(taskid);
                    var baseInfoDic = await _testServerAPI.GetBaseInfoAsync(taskid);

                    //汇总场景描述
                    var sceneRemarkArr = await _testServerAPI.GetSceneRemarkAsync(sceneId!);
                    if (sceneRemarkArr != null)
                    {
                        sceneDescList.Add(sceneRemarkArr);
                    }

                    //汇总任务压力机IP
                    await JmeterIpsToAdd(taskid);

                    //对象名称
                    var caseName = projectCaseNameDic!.CaseName;

                    //对象描述
                    var caseDesc = projectCaseNameDic!.CaseDesc;
                    if (caseDesc != null)
                    {
                        if (!caseDescDic.ContainsKey(caseName))
                        {
                            string[] caseDescArr = caseDesc.Split('\n');
                            caseDescDic.Add(caseName, caseDescArr);
                        }
                    }

                    //场景名称
                    //var sceneName = $"sceneName{randomNumber}";//projectCaseNameDic!.SceneName;
                    var sceneName = projectCaseNameDic!.SceneName;

                    sceneLastVersion.Add($"{caseName}{sceneName}", taskInfo.LastVersion ?? string.Empty);
                    sceneLastTps.Add($"{caseName}{sceneName}", taskInfo.LastTps ?? string.Empty);

                    //总线程数
                    //string threads = "1000";//baseInfoDic!.NumThreads;
                    string threads = baseInfoDic!.NumThreads ?? string.Empty;

                    /*生成AGG图片*/
                    await GenerateAggImageAsync(caseName, sceneName, sceneId!, threads, taskid);

                    /*生成TPS图片*/
                    await GenerateTpsImageAsync(caseName, sceneName, sceneId!, threads, taskid);

                    /*生成Prom图片*/
                    await GeneratePromImageAsync(planId, caseName, sceneName, sceneId!, threads, taskid, token);

                    /*生成Counter图片*/
                    await GenerateCounterImageAsync(nodeList, caseName, sceneName, sceneId!, threads, taskid);
                    _logger.Information($"任务ID：{taskid}，柜台节点：{string.Join(" ", nodeList)}");

                }

                var planName = await _testServerAPI.GetPlanNameAsync(planId);
                //var planName = "测试计划名称";
                var reportFilePath = await GenAsync(planName, testVersion, tester, caseDescDic,sceneDescList, linkIpList, ImagesRepositoryDic, ProjectPressMachineList, sceneLastVersion, sceneLastTps,token);
                ProjectPressMachineList.Clear();
                ImagesRepositoryDic.Clear();

                reportTask.Status = "completed";
                reportTask.DownloadUrl = reportFilePath;      // ← 添加这一行
                reportTask.CompletedAt = DateTime.Now;         // ← 添加这一行
                ReportTaskStorage.Update(reportId, reportTask);  // ✅ 添加：更新到存储
                // return reportFilePath;


            }
            catch (OperationCanceledException)
            {
                _logger.Information("报告生成已被用户取消");
                var reportTask = ReportTaskStorage.Get(reportId);
                if (reportTask != null)
                {
                    reportTask.Status = "failed";
                    reportTask.ErrorMessage = "用户主动停止";
                    ReportTaskStorage.Update(reportId, reportTask);
                }
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "报告生成失败");
                var reportTask = ReportTaskStorage.Get(reportId);
                if (reportTask != null)
                {
                    reportTask.Status = "failed";
                    reportTask.ErrorMessage = ex.Message;
                    ReportTaskStorage.Update(reportId, reportTask);
                }
            }
        }

        public async Task<string> GenAsync(string? planName, string testVersion, string tester, Dictionary<string, string[]> caseDescDic, List<string[]> sceneDescList, List<List<string>>? linkIpList, Dictionary<string, Dictionary<string, SortedList<int, string>>>? ImagesRepositoryDic, List<string> ProjectPressMachineList,Dictionary<string,string> sceneLastVersion, Dictionary<string, string> sceneLastTps, CancellationToken token)
        {
            if (ImagesRepositoryDic == null)
            {
                var errMsg = $"未采集到场景及图片信息！！";
                _logger.Error(errMsg);
                throw new Exception(errMsg);
            }

            _logger.Information($"===测试报告-生成开始===");
            string reportPath = ConfigInfo.ReportPath();
            string reportName = $"{(string.IsNullOrWhiteSpace(planName) ? "非计划" : planName)}-性能测试报告";
            string reportFilePath = $"{Path.Combine(reportPath, reportName)}-{DateTime.Now:yyyyMMdd-HHmmss}.docx";
            var (TextLeft, TextCenter, _) = Tools.TextAlignment();
            var (FontBoldYes, FontBoldNo) = Tools.FontBold();
            var (TextIndent1, TextIndent2, _) = Tools.TextIndent();

            using (WordprocessingDocument wordDocument = WordprocessingDocument.Create(reportFilePath, WordprocessingDocumentType.Document))
            {
                //1.添加主文档部分
                MainDocumentPart mainPart = wordDocument.AddMainDocumentPart();
                SetSimpleDefaultFont(mainPart);
                mainPart.Document = new Document();
                //2.创建文档结构
                Body body = new();

                for (int i = 1; i <= 10; i++)
                {
                    body.AppendChild(AddText(TextCenter));
                }
                body.AppendChild(AddText($"性能测试报告", FontBoldYes, Tools.FontSizeDic("小一"), TextCenter));
                for (int i = 1; i <= 21; i++)
                {
                    body.AppendChild(AddText(TextCenter));
                }
                body.AppendChild(AddText($"版本编号：V2.0", FontBoldYes, Tools.FontSizeDic("四号"), TextLeft));
                body.AppendChild(AddText($"适用范围：中信建投证券股份有限公司 信息技术部", FontBoldYes, Tools.FontSizeDic("四号"), TextLeft));
                body.AppendChild(AddText($"发布时间：2025年11月", FontBoldYes, Tools.FontSizeDic("四号"), TextLeft));
                
                for (int i = 1; i <= 4; i++)
                {
                    body.AppendChild(AddText(TextCenter));
                }

                /*添加表格_发布*/
                string dName = "中信建投证券股份有限公司信息技术部电商系统性能测试组";
                AddTable_Release(body, dName, reportName, testVersion, tester, "", "", "", "", $"{DateTime.Today:yyyy.MM.dd}");
                
                for (int i = 1; i <= 24; i++)
                {
                    body.AppendChild(AddText(TextCenter));
                }

                /*1测试目的*/
                body.AppendChild(AddTitle("1测试目的", 1));
                body.AppendChild(AddText($"本报告是为了反映被测服务接口的性能表现，检查在大量用户并发访问的情况下系统的表现情况。", FontBoldNo, Tools.FontSizeDic("小四"), TextLeft, TextIndent1));
                body.AppendChild(AddText($"本次测试执行了事务响应时间、并发用户数、系统资源使用等方面的测试用例，以专业的性能测试工具，分析出当前系统的性能表现，以实际测试数据与预期的性能要求比较，检查系统是否达到既定的性能目标。", FontBoldNo, Tools.FontSizeDic("小四"), TextLeft, TextIndent1));
                _logger.Information($"已生成：1测试目的");

                /*2测试方案*/
                body.AppendChild(AddTitle("2测试方案", 1));
                _logger.Information($"已生成：2测试方案");

                body.AppendChild(AddTitle("2.1被测系统描述", 2));
                body.AppendChild(AddText($"蜻蜓点金APP是中信建投证券自主研发的为客户提供综合金融服务的移动终端，用户遍布全国30多个省、直辖市和自治区，累计服务用户超过1100万。APP集开户、行情、交易、理财、资讯、投顾、业务办理于一体，致力于提供专业、智能、全面的财富管理服务。", FontBoldNo, Tools.FontSizeDic("小四"), TextLeft, TextIndent1));
                _logger.Information($"已生成：2.1被测系统描述");

                body.AppendChild(AddTitle("2.2测试工具", 2));
                body.AppendChild(AddText($"《全链路压力测试平台》是一款基于Web的分布式性能测试解决方案，专为现代化应用系统设计的全链路压测平台。", FontBoldNo, Tools.FontSizeDic("小四"), TextLeft, TextIndent1));
                body.AppendChild(AddText($"本平台通过智能代理机管理，支持快速部署和配置JMeter压测环境，实现多台压力机的分布式并发测试。平台采用分层测试管理体系，以“项目-测试对象-测试场景-任务”四级结构科学组织测试内容，支持在线脚本编辑调试和数据预处理（如加密操作），大幅提升测试效率。", FontBoldNo, Tools.FontSizeDic("小四"), TextLeft, TextIndent1));
                body.AppendChild(AddText($"平台深度集成InfluxDB时序数据库，实时存储和分析压测数据，自动生成多维度的测试报告，包括聚合报告、TPS性能曲线等可视化图表。同时结合Prometheus监控体系，实现对系统资源的实时监控和性能指标可视化，为用户提供全面的性能洞察。", FontBoldNo, Tools.FontSizeDic("小四"), TextLeft, TextIndent1));
                body.AppendChild(AddText($"核心特色在于支持多接口测试结果的对比分析和综合报告生成，帮助企业构建从压力发起、实时监控到结果分析的全链路性能测试能力，为系统稳定性保障提供专业支撑。", FontBoldNo, Tools.FontSizeDic("小四"), TextLeft, TextIndent1));
                _logger.Information($"已生成：2.2测试工具");


                /*添加总场景描述*/
                body.AppendChild(AddTitle("2.3测试对象及场景", 2));
                int sceneDescIdx = 1;
                foreach (string[] sceneDescArr in sceneDescList)
                {
                    if (sceneDescArr != null)
                    {
                        foreach (string sceneDesc in sceneDescArr)
                        {
                            if (sceneDesc == sceneDescArr.First())
                            {
                                body.AppendChild(AddText($"{sceneDescIdx}）{sceneDesc}", FontBoldNo, Tools.FontSizeDic("小四"), TextLeft, TextIndent1));
                            }
                            else
                            {
                                body.AppendChild(AddText($"{sceneDesc}", FontBoldNo, Tools.FontSizeDic("小四"), TextLeft, TextIndent2));
                            }
                            sceneDescIdx++;
                        }
                    }
                }
                _logger.Information($"已生成：2.3测试对象及场景");

                /*3测试环境*/
                body.AppendChild(AddTitle("3测试环境", 1));
                _logger.Information($"已生成：3测试环境");

                /*压力机表格*/
                body.AppendChild(AddTitle("3.1发压机列表", 2));
                AddTable_Jmeter(body, ProjectPressMachineList);
                _logger.Information($"已生成：3.1发压机列表");
                body.AppendChild(AddText());//空行

                /*架构图*/
                body.AppendChild(AddTitle("3.2被测系统架构图", 2));
                string linkImage = Path.Combine(ConfigInfo.ImagesPath(), "linkImage.png");
                if (File.Exists(linkImage))
                {
                    body.AppendChild(await AddImageAsync(mainPart, linkImage));
                    _logger.Information($"已生成：3.2被测系统架构图");
                }

                /*监控机IP表*/
                body.AppendChild(AddTitle("3.3被测系统链路IP列表", 2));
                if (linkIpList != null && linkIpList.Count > 0)
                {
                    AddTable_Ip(body, linkIpList);
                    body.AppendChild(AddText());//空行
                    _logger.Information($"已生成：3.3被测系统链路IP列表");
                }

                /*4测试执行情况*/
                body.AppendChild(AddTitle("4测试执行情况", 1));
                _logger.Information($"已生成：4测试执行情况");

                int testObjectIdx = 0;
                int testSceneIdx = 0;
                //存放所有聚合图片，给汇总表使用
                List<string> counterImagesSummaryList = [];
                List<SceneSumTableData> resultTableDataList = [];
                //上一次测试对象名称
                string lastCaseName = string.Empty;
                string ins = ImageNameSeparator();

                //遍历场景
                foreach (KeyValuePair<string, Dictionary<string, SortedList<int, string>>> caseInfo in ImagesRepositoryDic)
                {
                    token.ThrowIfCancellationRequested(); 
                    string[] imageArr = caseInfo.Key.Split([ins], StringSplitOptions.RemoveEmptyEntries);
                    string caseName = imageArr[0];
                    string sceneName = imageArr[1];
                    string threadNum = imageArr[2];
                    string sceneId = imageArr[3];

                    /*测试对象*/
                    if (lastCaseName == caseName)
                    {
                        //多场景模式
                        testSceneIdx++;
                    }
                    else
                    {
                        testObjectIdx++;
                        //单场景模式
                        string testObjectTiele = $"4.{testObjectIdx}测试对象{testObjectIdx}：{caseName}";
                        body.AppendChild(AddTitle(testObjectTiele, 2));
                        //对象描述
                        if (caseDescDic.TryGetValue(caseName, out string[]? caseDescArr))
                        {
                            foreach (var caseDesc in caseDescArr)
                            {
                                body.AppendChild(AddText(caseDesc, FontBoldNo, Tools.FontSizeDic("小四"), TextLeft));
                            }
                        }
                        _logger.Information($"已生成：{testObjectTiele}");
                        testSceneIdx = 1;
                    }
                    lastCaseName = caseName;

                    /*测试场景*/
                    string testSceneNo = $"4.{testObjectIdx}.{testSceneIdx}";
                    string testSceneTitle = $"{testSceneNo}测试场景{testSceneIdx}：{sceneName}";
                    body.AppendChild(AddTitle(testSceneTitle, 3));

                    /*场景描述*/
                    body.AppendChild(AddText($"1.场景描述", FontBoldNo, Tools.FontSizeDic("小四"), TextLeft));

                    var sceneRemarkArr = await _testServerAPI.GetSceneRemarkAsync(sceneId);
                    if (sceneRemarkArr != null)
                    {
                        foreach (var sceneRemark in sceneRemarkArr)
                        {
                            body.AppendChild(AddText(sceneRemark, FontBoldNo, Tools.FontSizeDic("小四"), TextLeft, TextIndent1));
                        }
                    }
                    else
                    {
                        body.AppendChild(AddText("", FontBoldNo, Tools.FontSizeDic("小四"), TextLeft, TextIndent1));
                    }


                    body.AppendChild(AddText($"2.测试步骤", FontBoldNo, Tools.FontSizeDic("小四"), TextLeft));
                    body.AppendChild(AddText($"准备：确认网站、账号、压测脚本和监控就绪。", FontBoldNo, Tools.FontSizeDic("小四"), TextLeft, TextIndent1));
                    body.AppendChild(AddText($"执行：启动监控，用指定线程数压测。", FontBoldNo, Tools.FontSizeDic("小四"), TextLeft, TextIndent1));
                    body.AppendChild(AddText($"收尾：停止后收集压测报告和监控数据，分析瓶颈。", FontBoldNo, Tools.FontSizeDic("小四"), TextLeft, TextIndent1));
                    body.AppendChild(AddText($"3.测试通过标准", FontBoldNo, Tools.FontSizeDic("小四"), TextLeft));

                    //服务端完善后 oldVersion
                    if (sceneLastVersion.TryGetValue($"{caseName}{sceneName}", out string? oldVersion) && !string.IsNullOrEmpty(oldVersion))
                    {
                        body.AppendChild(AddText($"参考目前生产最新版本（版本_{oldVersion}）同名接口TPS，阈值不低于-10%。", FontBoldNo, Tools.FontSizeDic("小四"), TextLeft, TextIndent1));
                    }
                    else
                    {
                        body.AppendChild(AddText($"参考目前生产最新版本（版本_V）同名接口TPS，阈值不低于-10%。", FontBoldNo, Tools.FontSizeDic("小四"), TextLeft, TextIndent1));
                    }
                    body.AppendChild(AddText($"4.测试结果", FontBoldNo, Tools.FontSizeDic("小四"), TextLeft));
                    _logger.Information($"已生成：{testSceneTitle}");

                    var aggImagesList = new List<string>();
                    var tpsImagesList = new List<string>();
                    var promImagesList = new List<string>();
                    var counterImagesList = new List<string>();
                    if (caseInfo.Value.TryGetValue("agg", out SortedList<int, string>? value)) aggImagesList.AddRange(value.Values);
                    if (caseInfo.Value.TryGetValue("tps", out value)) tpsImagesList.AddRange(value.Values);
                    if (caseInfo.Value.TryGetValue("prom", out value)) promImagesList.AddRange(value.Values);
                    if (caseInfo.Value.TryGetValue("counter", out value)) counterImagesList.AddRange(value.Values);

                    string testImagesPath = ConfigInfo.ImagesPath();

                    /*添加聚合表格/图片*/
                    foreach (string aggImag in aggImagesList)
                    {
                        string filename = aggImag;
                        filename = Tools.SpecialCharEncode(filename);

                        /*添加表格_聚合报告*/
                        var aggData = GetAggData(aggImag);
                        AddTable_Agg(body, aggData);
                        //添加聚合图片
                        body.AppendChild(AddText($"聚合报告图", FontBoldNo, Tools.FontSizeDic("小四"), TextLeft));
                        body.AppendChild(await AddImageAsync(mainPart, Path.Combine(testImagesPath, filename)));
                        //汇总数据收集


                        var lastTps = string.Empty;
                        if (sceneLastTps.ContainsKey($"{caseName}{sceneName}"))
                        {
                            lastTps = sceneLastTps[$"{caseName}{sceneName}"];
                        }

                        resultTableDataList.Add(new SceneSumTableData
                        {
                            SceneNo = testSceneNo,
                            Threads = aggData.Threads,
                            SceneName = aggData.SceneName,
                            Tps = aggData.Tps,
                            LastTps = lastTps
                        });
                        //aggImagesSummaryList.Add($"{testSceneNo}{ins}{filename}");
                    }
                    _logger.Information($"已添加：AGG图");

                    /*添加TPS图片*/
                    foreach (string tpsImage in tpsImagesList)
                    {
                        string filename = tpsImage;
                        filename = Tools.SpecialCharEncode(filename);
                        body.AppendChild(AddText($"TPS图", FontBoldNo, Tools.FontSizeDic("小四"), TextLeft));
                        body.AppendChild(await AddImageAsync(mainPart, Path.Combine(testImagesPath, filename)));
                    }
                    _logger.Information($"已添加：TPS图");

                    /*添加监控表格/图片*/
                    var promImagesDic = new Dictionary<string, Dictionary<string, Dictionary<string, string>>>();
                    foreach (string promImage in promImagesList)
                    {
                        string filename = promImage;
                        filename = Tools.SpecialCharEncode(filename);
                        string[] separator = [ins];
                        string[] filenameArr = filename.Split(separator, StringSplitOptions.None);
                        string systemName = $"{filenameArr[3]}";
                        string moduleName = $"{filenameArr[4]}";
                        string ip = filenameArr[5];
                        if (!promImagesDic.TryGetValue(systemName, out var typeDict))
                        {
                            typeDict = [];
                            promImagesDic[systemName] = typeDict;
                        }
                        if (!typeDict.TryGetValue(moduleName, out var ipFileDic))
                        {
                            ipFileDic = [];
                            typeDict[moduleName] = ipFileDic;
                        }
                        ipFileDic.TryAdd(ip, filename);
                    }

                    if (promImagesList.Count + counterImagesList.Count > 0)
                    {
                        body.AppendChild(AddTitle($"服务器监控", 4));
                        _logger.Information($"已生成：服务器监控");
                    }

                    //监控图片输出
                    foreach (var systemInfo in promImagesDic)
                    {
                        //系统名称
                        string systemName = systemInfo.Key;
                        body.AppendChild(AddTitle(systemName, 5));

                        bool isLastSystem = systemInfo.Key == promImagesDic.Last().Key;
                        string systemTag = isLastSystem ? "└─" : "├─";
                        _logger.Information($"已生成：{systemTag}{systemName}");

                        foreach (var moduleInfo in systemInfo.Value)
                        {
                            //模块名称
                            string moduleName = moduleInfo.Key;
                            body.AppendChild(AddTitle(moduleName, 6));

                            bool isLastModule = moduleInfo.Key == systemInfo.Value.Last().Key;
                            string moduleTag = string.Empty;
                            moduleTag += isLastSystem ? "  " : "│ ";
                            moduleTag += isLastModule ? "└─" : "├─";
                            _logger.Information($"已生成：{moduleTag}{moduleName}");

                            foreach (var ipInfo in moduleInfo.Value)
                            {
                                //IP地址
                                string ip = ipInfo.Key;
                                string filename = ipInfo.Value;
                                var promTableData = GetPromData(filename);
                                body.AppendChild(AddTitle($"IP：{ip}", 7));

                                if (promTableData.IsInvalid)
                                {
                                    AddTable_Prom(body, promTableData);
                                    //添加监控图片
                                    body.AppendChild(await AddImageAsync(mainPart, Path.Combine(testImagesPath, filename)));
                                    string ipTag = string.Empty;
                                    bool isLastIp = ipInfo.Key == moduleInfo.Value.Last().Key;
                                    ipTag += isLastSystem ? "  " : "│ ";
                                    ipTag += isLastModule ? "  " : "│ ";
                                    ipTag += isLastIp ? "└─" : "├─";
                                    _logger.Information($"已生成：{ipTag}{ip}");
                                }
                                else
                                {
                                    body.AppendChild(AddText($"无有效监控数据", FontBoldNo, Tools.FontSizeDic("小四"), TextLeft, TextIndent1));
                                    _logger.Warning($"无有效监控数据：{ip}");
                                }
                            }
                        }
                    }

                    if (promImagesList.Count > 0)
                    {
                        body.AppendChild(AddTitle($"性能指标汇总", 5));
                        var promTableDataList = GetPromDataSum(promImagesList);
                        AddTable_PromSum(body, promTableDataList);
                        body.AppendChild(AddText());
                        _logger.Information($"已添加：普米图");
                    }

                    if (counterImagesList.Count > 0)
                    {
                        body.AppendChild(AddTitle($"柜台包速", 5));
                        _logger.Information($"已生成：柜台包速");
                        var sortCounterImagesList = SortBySubsystemNode(counterImagesList);
                        //添加柜台包速
                        foreach (string counterImage in sortCounterImagesList)
                        {
                            if (counterImage != null)
                            {
                                string[] separator = [ins];
                                string filename = counterImage;
                                //添加监控表格/图片
                                filename = Tools.SpecialCharEncode(filename);
                                string[] filenameArr = filename.Split(separator, StringSplitOptions.None);
                                string counterName = filenameArr[3];
                                string avgValue = filenameArr[4];
                                string maxValue = filenameArr[5];
                                //添加柜台名称标题
                                body.AppendChild(AddTitle(counterName, 6));
                                _logger.Information($"已生成： {counterName}");
                                body.AppendChild(AddText($"均值：{avgValue}", FontBoldNo, Tools.FontSizeDic("小四"), TextLeft));
                                body.AppendChild(AddText($"峰值：{maxValue}", FontBoldNo, Tools.FontSizeDic("小四"), TextLeft));
                                if(avgValue == "-1" && maxValue == "-1")
                                {
                                    _logger.Warning($"柜台包速数据无效：{counterName}");
                                }
                                else
                                {
                                    body.AppendChild(await AddImageAsync(mainPart, Path.Combine(testImagesPath, filename)));
                                }
                            }
                        }
                        _logger.Information($"已添加：包速图");
                    }
                }

                body.AppendChild(AddTitle($"5测试结果分析", 1));
                body.AppendChild(AddTitle($"5.1测试结果", 2));
                /*添加表格_性能汇总*/
                //var resultTableDataList = GetAggSumData(resultTableDataList);
                //newVersion, oldVersion
                
                AddTable_PerfSummary(body, testVersion, "", resultTableDataList);

                body.AppendChild(AddTitle($"5.2测试结论", 2));

                body.AppendChild(AddText());//空行
                body.AppendChild(AddText($"测试结果已与项目负责人和运维人员确认，本次测试通过。", FontBoldNo, Tools.FontSizeDic("小四"), TextLeft, TextIndent1));

                _logger.Information($"已生成：5测试结果分析");
                _logger.Information($"已生成：5.1测试结果");
                _logger.Information($"已生成：5.2测试结论");
                _logger.Information($"已生成：测试结果汇总表");
                _logger.Information($"===测试报告-生成结束===");

                // 将 body 添加到文档
                mainPart.Document.AppendChild(body);
                // 保存文档
                mainPart.Document.Save();

            }
            _logger.Information($"文件大小：{Tools.GetFileSize(reportFilePath)}");
            return reportFilePath;
        }

        public async Task StopGeneration()
        {
            _cancellationTokenSource?.Cancel();
        }

        #region 执行前检查
        public async Task<List<string>> CheckTaskidStatus(List<string> taskidList)
        {
            var errMsgList = new List<string>();
            foreach (var taskid in taskidList)
            {
                var sceneInfo = await _testServerAPI.GetProjectCaseNameAsync(taskid);
                var baseInfo = await _testServerAPI.GetBaseInfoAsync(taskid);

                var caseName = baseInfo?.CaseName;
                var sceneName = sceneInfo?.SceneName;
                var threadNum = baseInfo?.NumThreads;
                var caseId = await _testServerAPI.GetCaseIdAsync(taskid);

                if (string.IsNullOrEmpty(caseId) || string.IsNullOrEmpty(sceneName) || string.IsNullOrEmpty(threadNum) || string.IsNullOrEmpty(caseName))
                {
                    var errMsg = $"报告生成业务已终止！（任务信息缺失：任务ID={taskid} 用例ID={caseId} 场景名={sceneName} 线程数={threadNum}）";
                    _logger.Error(errMsg);
                    errMsgList.Add(errMsg);
                }
            }
            return errMsgList;
        }
        #endregion

        #region 压力机汇总
        private async Task JmeterIpsToAdd(string taskid)
        {
            var jmeterIpList = await _testServerAPI.GetMachineListAsync(taskid);
            if (jmeterIpList != null)
            {
                foreach (var jmeterIp in jmeterIpList)
                {
                    if (ProjectPressMachineList != null && !ProjectPressMachineList.Contains(jmeterIp))
                    {
                        ProjectPressMachineList.Add(jmeterIp);
                    }
                }

                if (ProjectPressMachineList != null)
                {
                    ProjectPressMachineList = [.. ProjectPressMachineList
                    .Select(ip => IPAddress.Parse(ip))
                    .OrderBy(ip => ip.ToString())
                    .Select(ip => ip.ToString())];
                }
            }
        }
        #endregion

        #region 添加正文
        public static Paragraph AddText(string text, bool fontBold, float fontSize, JustificationValues textAlignment, int? textIndent = null)
        {
            return CreateText(text, fontBold, fontSize, textAlignment, textIndent);
        }
        public static Paragraph AddText(JustificationValues textAlignment)
        {
            return CreateEmptyLine(textAlignment);
        }
        public static Paragraph AddText()
        {
            return CreateEmptyLine();
        }
        #endregion

        #region 添加标题
        public static Paragraph AddTitle(string text, int outlineLevel = 1)
        {
            return CreateTitle(text, outlineLevel);
        }
        #endregion

        #region 添加图片
        public async Task<Paragraph> AddImageAsync(MainDocumentPart mainPart, string imagePath)
        {
            var newHeight = await GetImageNewHeightAsync(imagePath, 555);
            return CreateImage(mainPart, imagePath, 555, newHeight);
        }
        #endregion

        #region 添加表格
        public static void AddTable_Release(Body body, string dName, string rName, string version, string tester, string testManager, string devManager, string operaManager, string busiTeamLead, string testDate)
        {
            // 准备表格数据
            List<List<string>> rows =
            [
                ["测试部门：", dName, "", "", "", ""],
                ["报告名称：", rName, "", "", "", "" ],
                ["机密分类：", "□ 核心商密    ☑ 普通商密    □ 非密", "", "", "版本号：", version ],
                ["测试人：", tester, "角色/职务", "性能测试工程师", "测试日期：", testDate ],
                ["审核人：", testManager, "角色/职务", "测试经理", "审核日期：", testDate ],
                ["", devManager, "角色/职务", "开发经理", "审核日期：", testDate ],
                ["", operaManager, "角色/职务", "运维经理", "审核日期：", testDate ],
                ["审批人：", busiTeamLead, "角色/职务", "业务组长", "审核日期：", testDate ]
            ];

            var mergeInfos = new List<CellMergeInfo>
            {
                //横向
                new(){
                    RowIndex = 0,
                    StartColumn = 1,
                    EndColumn = 5,
                    MergeText = dName,
                    IsVerticalMerge = false
                },
                //横向
                new(){
                     RowIndex = 1,
                     StartColumn = 1,
                     EndColumn = 5,
                     MergeText = rName,
                     IsVerticalMerge = false
                },
                //横向
                new(){
                     RowIndex = 2,
                     StartColumn = 1,
                     EndColumn = 3,
                     MergeText = "□ 核心商密    ☑ 普通商密    □ 非密",
                     IsVerticalMerge = false
                },
                //纵向
                new() {
                    StartRow = 4,
                    EndRow = 6,
                    StartColumn = 0,
                    EndColumn = 0,
                    MergeText = "审核人：",
                    IsVerticalMerge = true
                }
            };

            //auto：自动宽度，25%：占总宽度，1000：twips
            var columnWidths = new List<string>()
            {
                "1300",     // 第0列 
                "1300",     // 第1列
                "1300",     // 第2列 
                "1800",     // 第3列
                "1300",     // 第4列 
                "1300",     // 第5列 
            };
            var dataAlignments = new List<JustificationValues>
            {
                JustificationValues.Left,
                JustificationValues.Left,
                JustificationValues.Left,
                JustificationValues.Left,
                JustificationValues.Left,
                JustificationValues.Left
            };

            // 7. 添加表格
            body.AppendChild(CreateSampleTable(
                headers: [],
                rows: rows,
                hasBorders: true,
                width: "8300",
                columnWidths: columnWidths,
                mergeInfos: mergeInfos,
                dataAlignments: dataAlignments,
                tableAlignment: TableAlignment.Center
              ));
        }
        public static void AddTable_Jmeter(Body body, List<string> machineList)
        {
            List<List<string>> rows =
            [
                ["用途描述", "机器类型", "环境IP", "硬件配置", "数量"],
            ];
            string ipSet = IpCompressor.CompressIpList(machineList);

            rows.Add(["压力机", "虚拟机", ipSet, "16C32G", $"{machineList.Count}个"]);

            // 为不同行设置不同背景色
            var rowBackgroundColors = new List<System.Drawing.Color>()
            {
                System.Drawing.Color.LightGray,   // 第0行：浅灰色
            };

            // 7. 添加表格
            body.AppendChild(CreateSampleTable(
                headers: [],
                rows: rows,
                hasBorders: true,
                width: "8300",
                rowBackgroundColors: rowBackgroundColors,
                tableAlignment: TableAlignment.Center,
                boldRows: [0]
             ));
        }
        public static void AddTable_Ip(Body body, List<List<string>> rows)
        {
            // 准备表格数据

            List<string> headers = ["系统", "模块", "IP"];

            var mergeInfos = new List<CellMergeInfo>();

            int start = 0;
            for (int i = 0; i < rows.Count; i++)
            {
                // 如果下一个元素不同或者是最后一个元素
                if (i == rows.Count - 1 || rows[i][0] != rows[i + 1][0])
                {
                    mergeInfos.Add(new CellMergeInfo
                    {
                        StartRow = start,
                        EndRow = i,
                        StartColumn = 0,
                        EndColumn = 0,
                        MergeText = rows[i][0],
                        IsVerticalMerge = true
                    });
                    start = i + 1;
                }
            }

            //auto：自动宽度，25%：占总宽度，1000：twips
            var columnWidths = new List<string>()
            {
                "1500",     // 第0列 
                "1600",     // 第1列
                "5200",     // 第2列 
            };
            _ = new List<JustificationValues>
            {
                JustificationValues.Center,
                JustificationValues.Center,
                JustificationValues.Center
            };
            var dataAlignments = new List<JustificationValues>
            {
                JustificationValues.Center,
                JustificationValues.Left,
                JustificationValues.Left
            };
            var headBackgroundColors = new List<System.Drawing.Color>()
            {
                System.Drawing.Color.LightGray,   // 第0行：浅灰色
            };
            // 7. 添加表格
            body.AppendChild(CreateSampleTable(
                headers: headers,
                rows: rows,
                hasBorders: true,
                width: "8300",
                columnWidths: columnWidths,
                mergeInfos: mergeInfos,
                headBackgroundColors: headBackgroundColors,
                dataAlignments: dataAlignments,
                tableAlignment: TableAlignment.Center
              ));
        }
        public static void AddTable_Agg(Body body, AggTableData aggData)
        {
            List<List<string>> rows =
            [
                ["", "", "", "", "", "", ""],
                ["", "", "平均", "90%", "最小", "最大", ""],
                [aggData.Threads, aggData.Tps, aggData.Avg, aggData.Line90, aggData.Min, aggData.Max, aggData.Err],
            ];
            var mergeInfos = new List<CellMergeInfo>
            {
                //纵向
                new() {
                    StartRow = 0,           // 从第一行开始（索引0）
                    EndRow = 1,             // 合并到第三行（索引2）
                    StartColumn = 6,        // 第二列（索引1）
                    EndColumn = 6,          // 第二列
                    MergeText = "报错率",
                    IsVerticalMerge = true  // 纵向合并
                },
                //横向
                new() {
                    RowIndex = 0,
                    StartColumn = 2,
                    EndColumn = 5,
                    MergeText = "响应时间（秒）",
                    IsVerticalMerge = false

                },
                //纵向
                new() {
                    StartRow = 0,
                    EndRow = 1,
                    StartColumn = 1,
                    EndColumn = 1,
                    MergeText = "TPS",
                    IsVerticalMerge = true
                },
                //纵向
                new() {
                    StartRow = 0,
                    EndRow = 1,
                    StartColumn = 0,
                    EndColumn = 0,
                    MergeText = "并发数",
                    IsVerticalMerge = true
                }
            };

            // 为不同行设置不同背景色
            var rowBackgroundColors = new List<System.Drawing.Color>()
            {
                System.Drawing.Color.LightGray,   // 第0行：浅灰色
                System.Drawing.Color.LightGray    // 第1行：浅黄色
            };

            // 7. 添加表格
            body.AppendChild(CreateSampleTable(
                headers: [],
                rows: rows,
                hasBorders: true,
                width: "8300",
                mergeInfos: mergeInfos,
                rowBackgroundColors: rowBackgroundColors,
                tableAlignment: TableAlignment.Center,
                boldRows: [0, 1]
             ));
        }
        public static void AddTable_Prom(Body body, PromTableData promTableData)
        {
            // 准备表格数据
            List<List<string>> rows =
            [
                ["IP地址", "CPU", "", "内存", "网络", "", "磁盘", ""],
                ["", "均值", "峰值", "", "读", "写", "读", "写"],
                [
                    promTableData.Ip,
                    $"{promTableData.CpuAvg}%",
                    $"{promTableData.CpuMax}%",
                    $"{promTableData.MemAvg}%",
                    $"{promTableData.NetRead}Mb/s",
                    $"{promTableData.NetWrite}Mb/s",
                    $"{promTableData.DiskRead}KB/s",
                    $"{promTableData.DiskWrite}KB/s"
                ],
            ];
            List<CellMergeInfo> mergeInfos =
            [
                //横向
                new() {
                    RowIndex = 0,
                    StartColumn = 6,
                    EndColumn = 7,
                    MergeText = "磁盘",
                    IsVerticalMerge = false
                },
                //横向
               new() {
                   RowIndex = 0,
                   StartColumn = 4,
                   EndColumn = 5,
                   MergeText = "网络",
                   IsVerticalMerge = false
               },
                //纵向
                new() {
                    StartRow = 0,
                    EndRow = 1,
                    StartColumn = 3,
                    EndColumn = 3,
                    MergeText = "内存",
                    IsVerticalMerge = true
                },
                //横向
                new() {
                    RowIndex = 0,
                    StartColumn = 1,
                    EndColumn = 2,
                    MergeText = "CPU",
                    IsVerticalMerge = false

                },
                //纵向
                new() {
                    StartRow = 0,
                    EndRow = 1,
                    StartColumn = 0,
                    EndColumn = 0,
                    MergeText = "IP地址",
                    IsVerticalMerge = true
                }
            ];

            // 为不同行设置不同背景色
            var rowBackgroundColors = new List<System.Drawing.Color>()
            {
                System.Drawing.Color.LightGray,   // 第0行：浅灰色
                System.Drawing.Color.LightGray    // 第1行：浅黄色
            };

            //auto：自动宽度，25%：占总宽度，1000：twips
            var columnWidths = new List<string>()
            {
                "1800",      // 第0列
                "900",       // 第1列
                "900",       // 第2列
                "900",       // 第3列
                "1000",      // 第4列
                "1000",      // 第5列
                "1000",      // 第6列
                "1000",      // 第7列
                "1300"       // 第8列
            };

            // 7. 添加表格
            body.AppendChild(CreateSampleTable(
                headers: [],
                rows: rows,
                hasBorders: true,
                width: "8300",
                columnWidths: columnWidths,
                mergeInfos: mergeInfos,
                rowBackgroundColors: rowBackgroundColors,
                tableAlignment: TableAlignment.Center,
                boldRows: [0, 1]
             ));
        }
        public static void AddTable_PromSum(Body body, List<PromTableData> promTableDataList)
        {
            List<List<string>> rows =
            [
                ["", "", "", "", "", "", "", "", ""],
                ["", "", "均值", "峰值", "", "读", "写", "读", "写"]
            ];
            foreach (var ptd in promTableDataList)
            {
                rows.Add([$"{ptd.SystemName}-{ptd.ModuleName}",
                    ptd.Ip,
                    $"{ptd.CpuAvg}%",
                    $"{ptd.CpuMax}%",
                    $"{ptd.MemAvg}%",
                    $"{ptd.NetRead}Mb/s",
                    $"{ptd.NetWrite}Mb/s",
                    $"{ptd.DiskRead}KB/s",
                    $"{ptd.DiskWrite}KB/s"
                    ]);
            }
            List<CellMergeInfo> mergeInfos =
            [
                //横向
                new() {
                    RowIndex = 0,
                    StartColumn = 7,
                    EndColumn = 8,
                    MergeText = "磁盘",
                    IsVerticalMerge = false
                },
                //横向
               new()
               {
                   RowIndex = 0,
                   StartColumn = 5,
                   EndColumn = 6,
                   MergeText = "网络",
                   IsVerticalMerge = false
               },
                //纵向
                new()
                {
                    StartRow = 0,
                    EndRow = 1,
                    StartColumn = 4,
                    EndColumn = 4,
                    MergeText = "内存",
                    IsVerticalMerge = true
                },
                //横向
                new()
                {
                    RowIndex = 0,
                    StartColumn = 2,
                    EndColumn = 3,
                    MergeText = "CPU",
                    IsVerticalMerge = false

                },
                //纵向
                new()
                {
                    StartRow = 0,
                    EndRow = 1,
                    StartColumn = 1,
                    EndColumn = 1,
                    MergeText = "IP地址",
                    IsVerticalMerge = true
                },
                //纵向
                new()
                {
                    StartRow = 0,
                    EndRow = 1,
                    StartColumn = 0,
                    EndColumn = 0,
                    MergeText = "系统",
                    IsVerticalMerge = true
                }
            ];
            // 为不同行设置不同背景色
            var rowBackgroundColors = new List<System.Drawing.Color>()
            {
                System.Drawing.Color.LightGray,   // 第0行：浅灰色
                System.Drawing.Color.LightGray    // 第1行：浅黄色
            };

            //auto：自动宽度，25%：占总宽度，1000：twips
            var columnWidths = new List<string>()
            {
                "1800",    // 第0列
                "1800",    // 第1列
                "900",     // 第2列
                "900",     // 第3列
                "900",     // 第4列
                "1000",    // 第5列
                "1000",    // 第6列
                "1000",    // 第7列
                "1000",    // 第8列
                "1300"     // 第9列
            };

            // 7. 添加表格
            body.AppendChild(CreateSampleTable(
                headers: [],
                rows: rows,
                hasBorders: true,
                width: "10100",
                columnWidths: columnWidths,
                mergeInfos: mergeInfos,
                rowBackgroundColors: rowBackgroundColors,
                tableAlignment: TableAlignment.Center,
                boldRows: [0, 1],
                useFontColor: true
             ));
        }
        public static void AddTable_PerfSummary(Body body, string newVersion, string oldVersion, List<SceneSumTableData> resultTableDataList)
        {
            // 准备表格数据

            List<List<string>> dataList =
            [
                ["", "", "", "", "", ""],
                ["", "", "", newVersion, oldVersion, ""]
            ];
            foreach (var rtd in resultTableDataList)
            {
               //dataList.Add([rtd.SceneNo, rtd.Threads, rtd.SceneName, rtd.Tps, "", ""]);
                dataList.Add([rtd.SceneNo, rtd.Threads, rtd.SceneName, rtd.Tps, rtd.LastTps, rtd.TpsChangeRate]);
            }

            var mergeInfos = new List<CellMergeInfo>
            {
                //纵向
                new(){
                    StartRow = 0,
                    EndRow = 1,
                    StartColumn = 5,
                    EndColumn = 5,
                    MergeText = "差值",
                    IsVerticalMerge = true
                },
                //横向
                new(){
                    RowIndex = 0,
                    StartColumn = 3,
                    EndColumn = 4,
                    MergeText = "TPS",
                    IsVerticalMerge = false

                },
                //纵向
                new(){
                    StartRow = 0,
                    EndRow = 1,
                    StartColumn = 2,
                    EndColumn = 2,
                    MergeText = "测试场景",
                    IsVerticalMerge = true
                },
                //纵向
                new(){
                    StartRow = 0,
                    EndRow = 1,
                    StartColumn = 1,
                    EndColumn = 1,
                    MergeText = "并发量",
                    IsVerticalMerge = true
                },
                //纵向
                new(){
                    StartRow = 0,
                    EndRow = 1,
                    StartColumn = 0,
                    EndColumn = 0,
                    MergeText = "场景编号",
                    IsVerticalMerge = true
                }
            };

            // 为不同行设置不同背景色
            var rowBackgroundColors = new List<System.Drawing.Color>()
            {
                System.Drawing.Color.LightGray,   // 第0行：浅灰色
                System.Drawing.Color.LightGray    // 第1行：浅黄色
            };

            //auto：自动宽度，25%：占总宽度，1000：twips
            var columnWidths = new List<string>()
            {
                "1000",    // 第0列
                "900",     // 第1列
                "3300",    // 第2列
                "1100",    // 第3列
                "1100",    // 第4列
                "900"      // 第5列
            };
            // 自定义数据行对齐方式
            var dataAlignments = new List<JustificationValues>
            {
                JustificationValues.Center,
                JustificationValues.Center,
                JustificationValues.Left,
                JustificationValues.Center,
                JustificationValues.Center,
                JustificationValues.Center
            };
            var cellAlignment = new Dictionary<string, JustificationValues>
            {
                { "0,2",JustificationValues.Center}
            };
            // 7. 添加表格
            body.AppendChild(CreateSampleTable(
                headers: [],
                rows: dataList,
                hasBorders: true,
                width: "8300",
                dataAlignments: dataAlignments,
                cellAlignment: cellAlignment,
                columnWidths: columnWidths,
                mergeInfos: mergeInfos,
                rowBackgroundColors: rowBackgroundColors,
                tableAlignment: TableAlignment.Center,
                boldRows: [0, 1]
             ));
        }
        #endregion

        #region 图片解析
        public static AggTableData GetAggData(string image)
        {
            string ins = ImageNameSeparator();
            string[] imageArr = image.Split([ins], StringSplitOptions.RemoveEmptyEntries);
            return new AggTableData()
            {
                CaseName = imageArr[0],
                SceneName = imageArr[1],
                Threads = imageArr[2],
                Tps = imageArr[3],
                Avg = MsTos(imageArr[4]),
                Line90 = MsTos(imageArr[5]),
                Min = MsTos(imageArr[6]),
                Max = MsTos(imageArr[7]),
                Err = imageArr[8]

            };
        }
        private static string MsTos(string ms)
        {
            return (double.Parse(ms) / 1000.0).ToString("F3");
        }
        public static PromTableData GetPromData(string image)
        {
            string ins = ImageNameSeparator();
            string[] imageArr = image.Split([ins], StringSplitOptions.RemoveEmptyEntries);
            return new PromTableData()
            {
                CaseName = imageArr[0],
                SceneName = imageArr[1],
                Threads = imageArr[2],
                SystemName = imageArr[3],
                ModuleName = imageArr[4],
                Ip = imageArr[5],
                CpuAvg = imageArr[6],
                CpuMax = imageArr[7],
                MemAvg = imageArr[8],
                NetRead = imageArr[9],
                NetWrite = imageArr[10],
                DiskRead = imageArr[11],
                DiskWrite = imageArr[12]
            };
        }

        public static List<PromTableData> GetPromDataSum(List<string> images)
        {
            var promTableDataList = new List<PromTableData>();
            foreach (string image in images)
            {
                string ins = ImageNameSeparator();
                string[] imageArr = image.Split([ins], StringSplitOptions.RemoveEmptyEntries);
                promTableDataList.Add(new PromTableData
                {
                    CaseName = imageArr[0],
                    SceneName = imageArr[1],
                    Threads = imageArr[2],
                    SystemName = imageArr[3],
                    ModuleName = imageArr[4],
                    Ip = imageArr[5],
                    CpuAvg = imageArr[6],
                    CpuMax = imageArr[7],
                    MemAvg = imageArr[8],
                    NetRead = imageArr[9],
                    NetWrite = imageArr[10],
                    DiskRead = imageArr[11],
                    DiskWrite = imageArr[12]
                });

                //promDataList.Add(new List<string> { $"{imageArr[2]}-{imageArr[3]}", $"{imageArr[4]}", $"{imageArr[5]}%", $"{imageArr[6]}%", $"{imageArr[7]}%", $"{imageArr[8]}Mb/s", $"{imageArr[9]}Mb/s", $"{imageArr[10]}KB/s", $"{imageArr[11]}KB/s" });
            }
            return promTableDataList;
        }
        public static List<List<string>> GetPromDataSum123(List<string> images)
        {
            var promDataList = new List<List<string>>();
            foreach (string image in images)
            {
                string ins = ImageNameSeparator();
                string[] imageArr = image.Split([ins], StringSplitOptions.RemoveEmptyEntries);
                promDataList.Add([$"{imageArr[2]}-{imageArr[3]}", $"{imageArr[4]}", $"{imageArr[5]}%", $"{imageArr[6]}%", $"{imageArr[7]}%", $"{imageArr[8]}Mb/s", $"{imageArr[9]}Mb/s", $"{imageArr[10]}KB/s", $"{imageArr[11]}KB/s"]);
            }
            return promDataList;
        }


        public static async Task<(int width, int height)> GetImageDimensionsAsync(string imagePath)
        {
            var image = await Image.LoadAsync<Rgba32>(imagePath);
            return (image.Width, image.Height);
        }
        public async Task<int> GetImageNewHeightAsync(string imagePath, int newWidth)
        {
            var (width, height) = await GetImageDimensionsAsync(imagePath);
            double ratio = (double)height / width;
            int newHeight = (int)(newWidth * ratio);
            return newHeight;
        }
        public static int GetImageNewHeight(int width, int height, int newWidth)
        {
            double ratio = (double)height / width;
            int newHeight = (int)(newWidth * ratio);
            return newHeight;
        }
        public static string ImageNameSeparator()
        {
            return "##";//后续读取配置文件内容
        }
        #endregion

        #region 图片生成
        //Link
        private async Task GenerateLinkImageAsync(string? planId)
        {
            Stream? linkImageStream = await _testServerAPI.GetLinkImageAsync(planId);
            if (linkImageStream != null)
            {
                Image image = await Image.LoadAsync(linkImageStream);
                string imageName = "linkImage.png";
                string imagesPath = Path.Combine(ConfigInfo.ImagesPath(), imageName);
                image.Save(imagesPath);
            }
        }
        //AGG
        private async Task GenerateAggImageAsync(string caseName, string sceneName, string sceneId, string threads, string taskid)
        {
            var ins = ImageNameSeparator();
            var aggResponse = await _influxService.GetAggregatedDataAsync(taskid);
            if (aggResponse == null) return;
            string tps = "", avg = "", line90 = "", min = "", max = "", err = "";
            foreach (var aggRow in aggResponse)
            {
                if (aggRow.Label == "TOTAL")
                {
                    tps = aggRow.Throughput.ToString();
                    avg = aggRow.Average.ToString();
                    line90 = aggRow.Percent90Line.ToString();
                    min = aggRow.Min.ToString();
                    max = aggRow.Maximum.ToString();
                    err = aggRow.ErrorPercent;
                }
            }
            var imageName = $"{caseName}{ins}{sceneName}{ins}{threads}{ins}{tps}{ins}{avg}{ins}{line90}{ins}{min}{ins}{max}{ins}{err}{ins}agg.png";
            var isSuccess = TableImagesService.GenAggImage(aggResponse, imageName);
            if (isSuccess && ImagesRepositoryDic != null)
            {
                await ThreeLevelDicStore(ImagesRepositoryDic, $"{caseName}{ins}{sceneName}{ins}{threads}{ins}{sceneId}{ins}", "agg", imageName);
            }
        }
       
        //TPS
        private async Task GenerateTpsImageAsync(string caseName, string sceneName, string sceneId, string threads, string taskid)
        {
            var ins = ImageNameSeparator();
            var tpsResponse = await _influxService.GetTotalTpsSplitAsync(taskid);
            if (tpsResponse == null) return;
            var imageName = $"{caseName}{ins}{sceneName}{ins}{threads}{ins}tps.png";
            var isSuccess = LineImagesService.GenTpsImage(tpsResponse, imageName);
            if (isSuccess && ImagesRepositoryDic != null)
            {
                await ThreeLevelDicStore(ImagesRepositoryDic, $"{caseName}{ins}{sceneName}{ins}{threads}{ins}{sceneId}{ins}", "tps", imageName);
            }
        }
        //Prom
        
        private async Task GeneratePromImageAsync(string? planId, string caseName, string sceneName, string sceneId, string threads, string taskid, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var ins = ImageNameSeparator();
            var monitorIps = await _testServerAPI.GetSceneMonitorIpsAsync(planId, taskid);
            int genCount = 0;
            int ipCount = monitorIps.Count;

            var parallelOptions = new ParallelOptions
            {
                MaxDegreeOfParallelism = 10,
            };
            await Parallel.ForEachAsync(monitorIps, parallelOptions, async (ipInfo, ct) =>
            {
                ct.ThrowIfCancellationRequested();
                int sortId = monitorIps.IndexOf(ipInfo);
                var systemName = ipInfo[0];
                var moduleName = ipInfo[1];
                var ip = ipInfo[2];

                var testTimeDic = await _testServerAPI.GetTestTimeCompletedAsync(taskid);
                if (testTimeDic == null) return;//退出当前循环，继续下一个循环
                //开始时间
                var startTime = Tools.TestServerTimeToTimestamp13(testTimeDic.StartTime);
                //结束时间
                var endTime = Tools.TestServerTimeToTimestamp13(testTimeDic.EndTime);
                var promResponse = await _prometheusAPI.GetPromDataAsync(ip, startTime, endTime);
                if (promResponse == null) return;

                var promRows = JsonHelper.ParsePromData(promResponse);
                var cpuValue = promRows[0].YValues;
                var memvalue = promRows[1].YValues;
                var netrValue = promRows[2].YValues;
                var netwValue = promRows[3].YValues;
                var diskrValue = promRows[4].YValues;
                var diskwValue = promRows[5].YValues;

                var ca = cpuValue.Length > 0 ? cpuValue.Average().ToString("F0") : "-1";
                var cm = cpuValue.Length > 0 ? cpuValue.Max().ToString("F0") : "-1";
                var ma = memvalue.Length > 0 ? memvalue.Average().ToString("F0") : "-1";
                var nr = netrValue.Length > 0 ? netrValue.Average().ToString("F0") : "-1";
                var nw = netwValue.Length > 0 ? netwValue.Average().ToString("F0") : "-1";
                var dr = diskrValue.Length > 0 ? diskrValue.Average().ToString("F0") : "-1";
                var dw = diskwValue.Length > 0 ? diskwValue.Average().ToString("F0") : "-1";
                var imageName = $"{caseName}{ins}" +
                    $"{sceneName}{ins}" +
                    $"{threads}{ins}" +
                    $"{systemName}{ins}" +
                    $"{moduleName}{ins}" +
                    $"{ip}{ins}" +
                    $"{ca}{ins}" +
                    $"{cm}{ins}" +
                    $"{ma}{ins}" +
                    $"{nr}{ins}" +
                    $"{nw}{ins}" +
                    $"{dr}{ins}" +
                    $"{dw}{ins}prom.png";


                var imageSucess = LineImagesService.GenPromImage(promRows, imageName);
                if (imageSucess && ImagesRepositoryDic != null)
                {
                    await ThreeLevelDicStore(ImagesRepositoryDic, $"{caseName}{ins}{sceneName}{ins}{threads}{ins}{sceneId}{ins}", "prom", imageName, sortId);
                    genCount++;
                    if (genCount % 10 == 0 || genCount == ipCount)
                    {
                        _logger.Information($"已生成：{genCount}/{ipCount}");
                    }
                }
            });
        }

        //Counter
        private async Task GenerateCounterImageAsync(List<string> nodeList, string caseName, string sceneName, string sceneId, string threads, string taskid)
        {
            foreach (var node in nodeList)
            {
                static (string nodeName, string imageTitle) GetNodeInfo(string node)
                {
                    return node switch
                    {
                        "jd1" => ("子系统-节点一", "Node1"),
                        "jd2" => ("子系统-节点二", "Node2"),
                        "jd3" => ("子系统-节点三", "Node3"),
                        "jd4" => ("子系统-节点四", "Node4"),
                        "jd5" => ("子系统-节点五", "Node5"),
                        "rzrq" => ("子系统-融资融券", "RZRQ"),
                        _ => ("", "")
                    };
                }
                var (nodeName, imageTitle) = GetNodeInfo(node);
                if (string.IsNullOrEmpty(nodeName)) continue;

                var testTimeDic = await _testServerAPI.GetTestTimeCompletedAsync(taskid);
                if (testTimeDic == null) continue;
                //开始时间
                var startTime = Tools.TestServerTimeToTimestamp13(testTimeDic.StartTime);
                //结束时间
                var endTime = Tools.TestServerTimeToTimestamp13(testTimeDic.EndTime);
                var response = await _prometheusAPI.GetCounterSpeedAsync(nodeName, startTime, endTime);

                var counterData = JsonHelper.ParseCounterData(imageTitle, response);

                var dataValues = counterData.YValues;

                if (string.IsNullOrWhiteSpace(counterData.Title) && dataValues == null)
                {
                    continue;
                }
                var avgValue = dataValues.Length > 0 ? dataValues.Average().ToString("F0") : "-1";
                var maxValue = dataValues.Length > 0 ? dataValues.Max().ToString("F0") : "-1";
                var ins = ImageNameSeparator();
                var imageName = $"{caseName}{ins}{sceneName}{ins}{threads}{ins}{nodeName}{ins}{avgValue}{ins}{maxValue}{ins}counter.png";
                var imageSucess = LineImagesService.GenCounterImage(counterData, imageName);
                if (imageSucess && ImagesRepositoryDic != null)
                {
                    await ThreeLevelDicStore(ImagesRepositoryDic, $"{caseName}{ins}{sceneName}{ins}{threads}{ins}{sceneId}{ins}", "counter", imageName, nodeList.IndexOf(node));
                }
            }
        }
        #endregion

        #region 图片存储

        private static async Task ThreeLevelDicStore(Dictionary<string, Dictionary<string, SortedList<int, string>>> imagesRepositoryDic, string oneLevel, string twoLevel, string threeLevel, int sortId = 0)
        {
            if (!imagesRepositoryDic.TryGetValue(oneLevel, out var typeDict))
            {
                typeDict = [];
                imagesRepositoryDic[oneLevel] = typeDict;
            }
            if (!typeDict.TryGetValue(twoLevel, out var imageList))
            {
                imageList = [];
                typeDict[twoLevel] = imageList;
            }
            if (!imageList.ContainsValue(threeLevel))
            {
                imageList.Add(sortId, threeLevel);
            }
        }
        #endregion

        #region 工具类
        public static List<string> SortBySubsystemNode(List<string> list)
        {
            if (list == null || list.Count == 0)
                return list ?? [];

            var nodeNumberMap = new Dictionary<string, int>
            {
                {"一", 1}, {"二", 2}, {"三", 3}, {"四", 4}, {"五", 5},
            };

            return [.. list
                .OrderBy(x =>
                {
                    string nodeName = x.Split("##")[3];

                    if (nodeName.StartsWith("子系统-节点"))
                    {
                        string numChinese = nodeName.Replace("子系统-节点", "");
                        return nodeNumberMap.TryGetValue(numChinese, out int value) ? value : 999;
                    }

                    return 999;  // 非节点排最后
                })];
        }
        #endregion

    }

    public class AggTableData
    {
        public string CaseName { get; set; } = string.Empty;
        public string SceneName { get; set; } = string.Empty;
        public string Threads { get; set; } = string.Empty;
        public string Tps { get; set; } = string.Empty;
        public string Avg { get; set; } = string.Empty;
        public string Line90 { get; set; } = string.Empty;
        public string Min { get; set; } = string.Empty;
        public string Max { get; set; } = string.Empty;
        public string Err { get; set; } = string.Empty;
    }

    public class PromTableData
    {
        public string CaseName { get; set; } = string.Empty;
        public string SceneName { get; set; } = string.Empty;
        public string Threads { get; set; } = string.Empty;
        public string SystemName { get; set; } = string.Empty;
        public string ModuleName { get; set; } = string.Empty;
        public string Ip { get; set; } = string.Empty;
        public string CpuAvg { get; set; } = string.Empty;
        public string CpuMax { get; set; } = string.Empty;
        public string MemAvg { get; set; } = string.Empty;
        public string NetRead { get; set; } = string.Empty;
        public string NetWrite { get; set; } = string.Empty;
        public string DiskRead { get; set; } = string.Empty;
        public string DiskWrite { get; set; } = string.Empty;
        public bool IsInvalid => CpuAvg != "-1" && CpuMax != "-1" && MemAvg != "-1" && NetRead != "-1" && NetWrite != "-1" && DiskRead != "-1" && DiskWrite != "-1";
    }

    public class SceneSumTableData
    {
        public string SceneNo { get; set; } = string.Empty;
        public string Threads { get; set; } = string.Empty;
        public string SceneName { get; set; } = string.Empty;
        public string Tps { get; set; } = string.Empty;
        public string LastTps { get; set; } = string.Empty;
        /// <summary>
        /// Tps 与 LastTps 的差值百分比，公式：(Tps / LastTps - 1) * 100%
        /// LastTps 为空时返回 "-"（表示无对比数据）
        /// </summary>
        public string TpsChangeRate =>
            decimal.TryParse(Tps, out var tps) &&
            decimal.TryParse(LastTps, out var lastTps) &&
            lastTps != 0
                ? ((tps / lastTps - 1) * 100).ToString("F1") + "%"
                : "-";  // LastTps为空或为0时显示 "-"

    }
}
