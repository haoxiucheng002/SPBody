using Serilog;
using SPBody.Models;
using ILogger = Serilog.ILogger;
using SPBody.Services;

namespace SPBody.Helpers
{
    public class EncryptionWorkflow
    {
        private static readonly ILogger _logger = Log.ForContext<EncryptionWorkflow>();

        public static async Task RunAsync(BodyEncryptRequest request, string operationId, CancellationToken cancellationToken)
        {
            bool useCache = request.UseCache;
            string caseName = request.CaseName;
            string branchName = useCache ? "缓存分支" : "非缓存分支";

            await Task.Run(async () =>
            {
                try
                {
                    if (useCache)
                    {
                        await UseCacheRun(request, operationId, cancellationToken);
                    }
                    else
                    {
                        await DisableCacheRun(request, operationId, cancellationToken);
                    }

                    await TaskProgress.CompleteAsync("===API execution finished===");
                }
                catch (OperationCanceledException)
                {
                    _logger.Information($"[{operationId}] {branchName} 操作被取消");
                    await TaskProgress.CancelAsync(branchName);
                }
                catch (Exception ex)
                {
                    _logger.Error($"[{operationId}] {branchName} 执行失败: {ex.Message}");
                    await TaskProgress.FailAsync(branchName, $"Failed：{ex.Message}");
                    throw;
                }

            }, cancellationToken);
        }

        private static async Task UseCacheRun(BodyEncryptRequest request, string operationId, CancellationToken cancellationToken)
        {

            string sm4Key = ConfigInfo.GetTicketSm4Key();
            string jypjKey = ConfigInfo.GetTicketJypjKey();
            int bodyEncThreads = ConfigInfo.GetTicketEncThreads();
            bool useDatSimplified = ConfigInfo.GetTicketDatSimplified();


            string caseName = request.CaseName;
            string casePath = Tools.GetScenePath(caseName);
            string finalBodyType = request.FinalBodyType;
            string cacheFile = Tools.GetCacheFilePath(caseName);

            var delDatCount = await Tools.DeleteDatFilesAsync(casePath);
            _logger.Information("[{id}] 删除旧的dat文件，文件数量：{msg}", operationId, delDatCount);

            _logger.Information("[{id}] [请求信息] 缓存文件分支", operationId);
            _logger.Information("[{id}] [请求信息] 场景名称：{msg}", operationId, caseName);
            _logger.Information("[{id}] [请求信息] 场景路径：{msg}", operationId, casePath);
            _logger.Information("[{id}] [请求信息] 缓存文件：{msg}", operationId, cacheFile);
            _logger.Information("[{id}] [请求信息] SM4Key：{msg}", operationId, sm4Key);
            _logger.Information("[{id}] [请求信息] JypjKey：{msg}", operationId, jypjKey);
            _logger.Information("[{id}] [请求信息] 包体类型：{msg}", operationId, finalBodyType);

            //Step.读取interface.ini
            string interfaceFilePath = Tools.GetInterfaceFilePath(caseName);
            _logger.Information("[{id}] [接口文件] 读取开始，文件路径：{msg}", operationId, interfaceFilePath);
            var interfaceLines = FileService.ParseInterfaceFile(interfaceFilePath);
            cancellationToken.ThrowIfCancellationRequested();
            _logger.Information("[{id}] [接口文件] 读取结束，接口数量：{msg}", operationId, interfaceLines.Count);

            //Step.读取缓存文件
            _logger.Information("[{id}] [缓存文件] 读取开始，文件路径：{msg}", operationId, cacheFile);
            var cacheData = FileService.ReadCacheFile(cacheFile);
            _logger.Information("[{id}] [缓存文件] 读取结束，文件行数：{msg}", operationId, cacheData.Count);
            cancellationToken.ThrowIfCancellationRequested();
            await TaskProgress.UpdateAsync("Read cache[2/3]", $"Lines：{cacheData.Count}");

            //Step.包体加密(Api)
            _logger.Information("[{id}] [包体加密] （多接口）加密开始", operationId);
            await BodyEncryptionService.GenerateEncryptedFilesAsync(operationId, interfaceLines, cacheData, useDatSimplified, sm4Key, jypjKey, caseName, bodyEncThreads, finalBodyType, onlyReadCache: true, cancellationToken);
            _logger.Information("[{id}] [包体加密] （多接口）加密结束", operationId);
            cancellationToken.ThrowIfCancellationRequested();
            await TaskProgress.UpdateAsync("Body encryption[3/3]", $"End");
        }

        private static async Task DisableCacheRun(BodyEncryptRequest request, string operationId, CancellationToken cancellationToken)
        {
            //Step.获取请求包体参数

            string getTicketIp = ConfigInfo.GetTicketIp();
            string getTicketPort = ConfigInfo.GetTicketPort();
            string sm4Key = ConfigInfo.GetTicketSm4Key();
            string jypjKey = ConfigInfo.GetTicketJypjKey();
            int ticketThreads = ConfigInfo.GetTicketThreads();
            int bodyEncThreads = ConfigInfo.GetTicketEncThreads();
            bool useDatSimplified = ConfigInfo.GetTicketDatSimplified();

            string getTicketBodyType = request.GetTicketBodyType;
            string caseName = request.CaseName;
            string casePath = Tools.GetScenePath(caseName);
            string cacheFile = Tools.GetCacheFilePath(caseName);
            string finalBodyType = request.FinalBodyType;

            var delDatCount = await Tools.DeleteDatFilesAsync(casePath);
            _logger.Information("[{id}] 删除旧的dat文件，文件数量：{msg}", operationId, delDatCount);

            _logger.Information($"""
                [{operationId}] [请求信息] 非缓存文件分支
                [{operationId}] [请求信息] 取票据地址：{getTicketIp}
                [{operationId}] [请求信息] 取票据端口：{getTicketPort}
                [{operationId}] [请求信息] 并发线程：{ticketThreads}
                [{operationId}] [请求信息] 场景名称：{caseName}
                [{operationId}] [请求信息] 场景路径：{casePath}
                [{operationId}] [请求信息] 缓存文件：{cacheFile}
                [{operationId}] [请求信息] SM4Key：{sm4Key}
                [{operationId}] [请求信息] JypjKey：{jypjKey}
                [{operationId}] [请求信息] 包体类型：{finalBodyType}
                """);
            cancellationToken.ThrowIfCancellationRequested();

            //Step.读取interface.ini
            string interfaceFilePath = Tools.GetInterfaceFilePath(caseName);
            _logger.Information("[{id}] [接口文件] 读取开始，文件路径：{msg}", operationId, interfaceFilePath);
            var interfaceLines = FileService.ParseInterfaceFile(interfaceFilePath);
            _logger.Information("[{id}] [接口文件] 读取结束，接口数量：{msg}", operationId, interfaceLines.Count);
            cancellationToken.ThrowIfCancellationRequested();
            await TaskProgress.UpdateAsync("Preparations[1/7]", $"Number of APIs：{interfaceLines.Count}");

            //Step.读取parameter.txt
            string parameterFilePath = Tools.GetParameterFilePath(caseName);
            _logger.Information("[{id}] [账号文件] 读取开始，文件路径：{msg}", operationId, parameterFilePath);
            var accountLines = FileService.ParseParameterFile(parameterFilePath);
            _logger.Information("[{id}] [账号文件] 读取结束，文件行数：{msg}", operationId, accountLines.Count);
            cancellationToken.ThrowIfCancellationRequested();
            await TaskProgress.UpdateAsync("Preparations[1/7]", $"Number of accounts：{accountLines.Count}");

            //Step.SM4字段加密
            _logger.Information("[{id}] [字段加密] 加密开始，预加密行数：{msg}", operationId, accountLines.Count);
            await SM4Helper.EncryptAsync(operationId, accountLines, sm4Key, cancellationToken);
            _logger.Information("[{id}] [字段加密] 加密结束，已加密行数：{msg}", operationId, accountLines.Count);
            cancellationToken.ThrowIfCancellationRequested();
            await TaskProgress.UpdateAsync("FieldEncryption[2/7]", $"End {accountLines.Count}");

            //Step.包体加密(Ticket)
            _logger.Information("[{id}] [包体加密] （取票据）加密开始，预加密行数：{msg}", operationId, accountLines.Count);
            var getTicketRequestDataList = await TicketRequestProcessor.GenerateAsync(operationId, caseName, accountLines, sm4Key, getTicketBodyType, cancellationToken);
            _logger.Information("[{id}] [包体加密] （取票据）加密结束，已加密行数：{msg}", operationId, getTicketRequestDataList.Count);
            cancellationToken.ThrowIfCancellationRequested();
            await TaskProgress.UpdateAsync("BodyEncryption[3/7]", $"End {getTicketRequestDataList.Count}");

            //Step.获取Ticket
            var processor = new TicketRequestProcessor();
            _logger.Information("[{id}] [取TICKET] 获取开始，预获取行数：{msg}", operationId, getTicketRequestDataList.Count);
            var accountLines_plus = await processor.ProcessTicketRequestsAsync(operationId, caseName, getTicketRequestDataList, ticketThreads, getTicketIp, getTicketPort, cancellationToken);
            _logger.Information("[{id}] [取TICKET] 获取结束，已获取行数：{msg}", operationId, accountLines_plus.Count);
            cancellationToken.ThrowIfCancellationRequested();
            await TaskProgress.UpdateAsync("GetTicket[4/7]", $"End {accountLines_plus.Count}");

            if (accountLines_plus.Count == 0)
                throw new Exception("业务终止：获取Ticket数量为0");

            //Step.生成票据
            _logger.Information("[{id}] [生成JYPJ] （取票据）加密开始，预加密行数：{msg}", operationId, accountLines_plus.Count);
            JypjHelper.Encrypt(accountLines_plus, jypjKey, cancellationToken);
            _logger.Information("[{id}] [生成JYPJ] （取票据）加密结束，已加密行数：{msg}", operationId, accountLines_plus.Count);
            cancellationToken.ThrowIfCancellationRequested();
            await TaskProgress.UpdateAsync("GenerateJypj[5/7]", $"End {accountLines_plus.Count}");

            //Step.包体加密(Api)
            _logger.Information("[{id}] [包体加密] （多接口）加密开始：{msg}", operationId);
            await BodyEncryptionService.GenerateEncryptedFilesAsync(operationId, interfaceLines, accountLines_plus, useDatSimplified, sm4Key, jypjKey, caseName, bodyEncThreads, finalBodyType, onlyReadCache: false, cancellationToken);
            _logger.Information("[{id}] [包体加密] （多接口）加密结束：{msg}", operationId);
            cancellationToken.ThrowIfCancellationRequested();
            await TaskProgress.UpdateAsync("BodyEncryption[6/7]", $"End");

            //Step.写入缓存文件
            _logger.Information(caseName, "[{id}] [写入缓存] （多接口）写入开始：{cacheFile}", operationId, cacheFile);
            FileService.WriteCacheFile(accountLines_plus, cacheFile);
            _logger.Information("[{id}] [写入缓存] （多接口）写入结束：{cacheFile}", operationId, cacheFile);
            cancellationToken.ThrowIfCancellationRequested();
            await TaskProgress.UpdateAsync("WriteCache[7/7]", $"End");
        }
    }
}
