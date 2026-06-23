using Dapper;
using DocumentFormat.OpenXml.Spreadsheet;
using Microsoft.EntityFrameworkCore.Infrastructure;
using MySqlConnector;
using Serilog;
using Serilog.Core;
using SPBody.Controllers;
using SPBody.Helpers;
using SPBody.Models;
using System.ComponentModel.DataAnnotations;
using System.Security.AccessControl;
using static SPBody.Services.TestServerAPI;
using ILogger = Serilog.ILogger;

namespace SPBody.Services
{
    public class DbService
    {
        /*
         * 暂时遗弃的类，后续如果需要直接操作数据库可以参考此类实现，当前主要通过TestServerAPI获取数据并存储到数据库中public DbService() { }
         */
        private static readonly ILogger _logger = Log.ForContext<EncryptionController>();
        private readonly string _connectionString;

        public DbService(string connectionString)
        {
            _connectionString = connectionString;
        }

        private MySqlConnection CreateConnection() => new(_connectionString);

        public static async Task<string> ConnectionString()
        {
            var connectionString = ConfigInfo.GetMysqlConfig();
            return connectionString;
        }

        public async Task WarmUpAsync()
        {
            try
            {
                using var conn = CreateConnection();
                await conn.OpenAsync();
                await conn.CloseAsync();
                _logger.Information("数据库预热成功");
            }
            catch (Exception ex)
            {
                _logger.Warning(ex, "数据库预热失败");
            }
        }

        // Details
        public async Task<int> AddDetailAsync(TestBaseInfo detail)
        {
            const string sql = @"
                INSERT INTO archive_detail (taskid, caseName, createTime, creatorName, csvFileName, duration, granularity, jarFileName, jmxFileName, logLevel, machineList, machineNum, numThreads, rampTime, realTime, remark, resultDesc, scenarioName, updateTime)
                VALUES(@Taskid, @CaseName, @CreateTime, @CreatorName, @CsvFileName, @Duration, @Granularity, @JarFileName, @JmxFileName, @LogLevel, @MachineList, @MachineNum, @NumThreads, @RampTime, @RealTime, @Remark, @ResultDesc, @ScenarioName, @UpdateTime);
                SELECT LAST_INSERT_ID();
            ";
            try
            {
                using var conn = CreateConnection();
                return await conn.ExecuteScalarAsync<int>(sql, detail);
            }
            catch (MySqlException ex)
            {
                // 数据库异常
                throw new InvalidOperationException($"数据库操作失败: {ex.Message}", ex);
            }
            catch (Exception ex)
            {
                // 其他异常
                throw new Exception($"添加 Detail 数据失败: {ex.Message}", ex);
            }
        }


        #region Agg
        public async Task<int> AddAggAsync(Agg agg)
        {
            const string sql = @"
                INSERT INTO agg (taskid, label, sample, avg, median, pct90, pct95, pct99, min, max, error, tps, rb, sb) 
                VALUES (@Taskid, @Label, @Sample, @Avg, @Median, @Pct90, @Pct95, @Pct99, @Min, @Max, @Error, @Tps, @Rb, @Sb);
                SELECT LAST_INSERT_ID();";
            try
            {
                using var conn = CreateConnection();
                return await conn.ExecuteScalarAsync<int>(sql, agg);
            }
            catch (MySqlException ex)
            {
                // 数据库异常
                throw new InvalidOperationException($"数据库操作失败: {ex.Message}", ex);
            }
            catch (Exception ex)
            {
                // 其他异常
                throw new Exception($"添加 AGG 数据失败: {ex.Message}", ex);
            }
        }
        public async Task<IEnumerable<AggShow>> GetAggAsync234234(string? planName, string? projectName, string? objectName, string? sceneName, string? taskid, string? mode)
        {
            string sql = "SELECT b.plan_name, " +
                         "b.project_name, " +
                         "b.object_name, " +
                         "b.scene_name, " +
                         "b.taskid, " +
                         "b.version AS Version, " +
                         "b.taskid, " +
                         "a.label, a.sample, " +
                         "a.avg, a.median, a.pct90, " +
                         "a.pct95, a.pct99, a.min, " +
                         "a.max, a.error, a.tps, a.rb, a.sb " +
                         "FROM agg a, archive_record b " +
                         "WHERE a.taskid = b.taskid AND a.taskid = @taskid";
            if (mode == "total" || string.IsNullOrEmpty(mode))
            {
                sql += " AND a.label = 'TOTAL'";
            }

            sql += " ORDER BY label";

            using var conn = CreateConnection();
            return await conn.QueryAsync<AggShow>(sql, new { Taskid = taskid });
        }

        public async Task<IEnumerable<AggShow>> GetAggAsync(string? planName, string? projectName, string? objectName, string? sceneName, string? taskid, string? mode)
        {
            string sql = "SELECT b.plan_name, " +
                         "b.project_name, " +
                         "b.object_name, " +
                         "b.scene_name, " +
                         "b.taskid, " +
                         "b.version AS Version, " +
                         "b.taskid, " +
                         "a.label, a.sample, " +
                         "a.avg, a.median, a.pct90, " +
                         "a.pct95, a.pct99, a.min, " +
                         "a.max, a.error, a.tps, a.rb, a.sb " +
                         "FROM agg a, archive_record b " +
                         "WHERE a.taskid = b.taskid";

            var parameters = new DynamicParameters();

            // 动态添加 WHERE 条件
            if (!string.IsNullOrEmpty(taskid))
            {
                sql += " AND a.taskid = @taskid";
                parameters.Add("@taskid", taskid);
            }

            if (!string.IsNullOrEmpty(planName))
            {
                sql += " AND b.plan_name = @planName";
                parameters.Add("@planName", planName);
            }

            if (!string.IsNullOrEmpty(projectName))
            {
                sql += " AND b.project_name = @projectName";
                parameters.Add("@projectName", projectName);
            }

            if (!string.IsNullOrEmpty(objectName))
            {
                sql += " AND b.object_name = @objectName";
                parameters.Add("@objectName", objectName);
            }

            if (!string.IsNullOrEmpty(sceneName))
            {
                sql += " AND b.scene_name = @sceneName";
                parameters.Add("@sceneName", sceneName);
            }

            // 添加 label 条件
            if (mode == "total" || string.IsNullOrEmpty(mode))
            {
                sql += " AND a.label = 'TOTAL'";
            }

            sql += " ORDER BY a.label";

            using var conn = CreateConnection();
            return await conn.QueryAsync<AggShow>(sql, parameters);
        }
        public async Task<(bool Exists, int Count)> GetAggExistsAsync(string taskid)
        {
            const string sql = "SELECT COUNT(*) FROM agg WHERE taskid = @taskid";
            using var conn = CreateConnection();
            var count = await conn.ExecuteScalarAsync<int>(sql, new { Taskid = taskid });
            return (count > 0, count);
        }

        #endregion

        #region Tps
        public async Task<int> AddTpsAsync(Tps tps)
        {
            const string sql = @"
                INSERT INTO tps (taskid, times, count, throughput, total_tps_split, transaction_tps_split, error, error_info) 
                VALUES (@Taskid, @Times, @Count, @Throughput, @Total_tps_split, @Transaction_tps_split, @Error, @Error_info);
                SELECT LAST_INSERT_ID();";
            try
            {
                using var conn = CreateConnection();
                return await conn.ExecuteScalarAsync<int>(sql, tps);
            }
            catch (MySqlException ex)
            {
                // 数据库异常
                throw new InvalidOperationException($"数据库操作失败: {ex.Message}", ex);
            }
            catch (Exception ex)
            {
                // 其他异常
                throw new Exception($"添加 TPS 数据失败: {ex.Message}", ex);
            }
        }
        public async Task<string?> GetTpsAsync(string taskid, string type)
        {
            var sql = $"SELECT {type} FROM tps WHERE taskid = @taskid";
            using var conn = CreateConnection();
            return await conn.ExecuteScalarAsync<string>(sql, new { Taskid = taskid });
        }
        public async Task<(bool Exists, int Count)> GetTpsExistsAsync(string taskid)
        {
            const string sql = "SELECT COUNT(*) FROM tps WHERE taskid = @taskid";
            using var conn = CreateConnection();
            var count = await conn.ExecuteScalarAsync<int>(sql, new { Taskid = taskid });
            return (count > 0, count);
        }
        #endregion

        #region Prom
        public async Task<int> AddPromAsync(Prom prom)
        {
            const string sql = @"
                INSERT INTO monitor (taskid, `system`, module, ip, data) 
                VALUES (@Taskid, @System, @Module, @Ip, @Data);
                SELECT LAST_INSERT_ID();";
            try
            {
                using var conn = CreateConnection();
                return await conn.ExecuteScalarAsync<int>(sql, prom);
            }
            catch (MySqlException ex)
            {
                // 数据库异常
                throw new InvalidOperationException($"数据库操作失败: {ex.Message}", ex);
            }
            catch (Exception ex)
            {
                // 其他异常
                throw new Exception($"添加 TPS 数据失败: {ex.Message}", ex);
            }
        }
        public async Task<Prom?> GetPromAsync(string taskid, string ip)
        {
            const string sql = "SELECT * FROM monitor WHERE taskid = @taskid AND ip = @ip";
            using var conn = CreateConnection();
            return await conn.QueryFirstOrDefaultAsync<Prom>(sql, new { Taskid = taskid, Ip = ip });
        }
        public async Task<(bool Exists, int Count)> GetPromExistsAsync(string taskid)
        {
            const string sql = "SELECT COUNT(*) FROM monitor WHERE taskid = @taskid";
            using var conn = CreateConnection();
            var count = await conn.ExecuteScalarAsync<int>(sql, new { Taskid = taskid});
            return (count > 0, count);
        }
        #endregion

        #region Speed
        public async Task<int> AddSpeedAsync(Speed speed)
        {
            const string sql = @"
                INSERT INTO speed (taskid, node, data) 
                VALUES (@Taskid, @Node, @Data);
                SELECT LAST_INSERT_ID();";
            try
            {
                using var conn = CreateConnection();
                return await conn.ExecuteScalarAsync<int>(sql, speed);
            }
            catch (MySqlException ex)
            {
                // 数据库异常
                throw new InvalidOperationException($"数据库操作失败: {ex.Message}", ex);
            }
            catch (Exception ex)
            {
                // 其他异常
                throw new Exception($"添加 TPS 数据失败: {ex.Message}", ex);
            }
        }
        public async Task<Speed?> GetSpeedAsync(string taskid, string node)
        {
            const string sql = "SELECT * FROM speed WHERE taskid = @taskid AND node = @node";
            using var conn = CreateConnection();
            return await conn.QueryFirstOrDefaultAsync<Speed>(sql, new { Taskid = taskid, Node = node });
        }
        public async Task<(bool Exists, int Count)> GetSpeedExistsAsync(string taskid)
        {
            const string sql = "SELECT COUNT(*) FROM speed WHERE taskid = @taskid";
            using var conn = CreateConnection();
            var count = await conn.ExecuteScalarAsync<int>(sql, new { Taskid = taskid});
            return (count > 0, count);
        }
        #endregion

        #region Task
        // 添加归档记录
        public async Task<int> AddArchiveRecordAsync(ArchiveRecord record)
        {
            const string sql = @"
            INSERT INTO archive_record (plan_name, project_name, object_name, scene_name, taskid, version) 
            VALUES (@PlanName, @ProjectName, @ObjectName, @SceneName, @Taskid, @Version);
            SELECT LAST_INSERT_ID();";
            using var conn = CreateConnection();
            return await conn.ExecuteScalarAsync<int>(sql, record);
        }
        // 获取归档树结构
        public async Task<List<RecordPlanInfo>> GetArchiveTreeAsync()
        {
            const string sql = @"
            SELECT 
                plan_name AS PlanName, 
                project_name AS ProjectName, 
                object_name AS ObjectName, 
                scene_name AS SceneName, 
                version AS Version,
                taskid AS Taskid   
            FROM archive_record 
            ORDER BY plan_name, project_name, object_name, scene_name, taskid";

            using var conn = CreateConnection();
            var records = await conn.QueryAsync<ArchiveRecord>(sql);

            // 构建层级结构
            var plans = new Dictionary<string, RecordPlanInfo>();

            foreach (var record in records)
            {
                // 获取或创建 Plan
                if (!plans.TryGetValue(record.PlanName, out var plan))
                {
                    plan = new RecordPlanInfo { PlanName = record.PlanName };
                    plans[record.PlanName] = plan;
                }

                // 获取或创建 Project
                var project = plan.Projects.FirstOrDefault(p => p.ProjectName == record.ProjectName);
                if (project == null)
                {
                    project = new RecordProjectInfo { ProjectName = record.ProjectName };
                    plan.Projects.Add(project);
                }

                // 获取或创建 Object
                var obj = project.Objects.FirstOrDefault(o => o.ObjectName == record.ObjectName);
                if (obj == null)
                {
                    obj = new RecordObjectInfo { ObjectName = record.ObjectName };
                    project.Objects.Add(obj);
                }

                // 获取或创建 Scene
                var scene = obj.Scenes.FirstOrDefault(s => s.SceneName == record.SceneName);
                if (scene == null)
                {
                    scene = new RecordSceneInfo { SceneName = record.SceneName };
                    obj.Scenes.Add(scene);
                }

                // 添加 Task
                scene.Tasks.Add(new RecordTaskInfo
                {
                    Taskid = record.Taskid
                });
            }

            return plans.Values.ToList();
        }
        /*
        {
          "planName": "测试计划名称",
          "projectName": "项目名称",
          "objectName": "对象名称",
          "sceneName": "场景名称",
        }
        */
        public async Task<List<string>> GetArchiveListAsync(string? planName,string? projectName,string? objectName,string? sceneName )
        {
            using var conn = CreateConnection();
            if (string.IsNullOrEmpty(planName))
            {
                var sql = $"SELECT plan_name FROM archive_record"; // null
                var records = await conn.QueryAsync<string>(sql, new { });
                return [.. records];
            }

            if (string.IsNullOrEmpty(projectName))
            {
                var sql = $"SELECT project_name FROM archive_record WHERE plan_name = @PlanName"; //1
                var records = await conn.QueryAsync<string>(sql, new { PlanName = planName });
                return [.. records];
            }

            if (string.IsNullOrEmpty(objectName))
            {
                var sql = $"SELECT object_name FROM archive_record WHERE plan_name = @PlanName AND project_name = @ProjectName"; //2
                var records = await conn.QueryAsync<string>(sql, new { PlanName = planName, ProjectName = projectName });
                return [.. records];
            }
            if (string.IsNullOrEmpty(sceneName))
            {
                var sql = $"SELECT scene_name FROM archive_record WHERE plan_name = @PlanName AND project_name = @ProjectName AND object_name = @ObjectName";//3
                var records = await conn.QueryAsync<string>(sql, new { PlanName = planName, ProjectName = projectName, ObjectName = objectName });
                return [.. records];
            }
            else
            {
                var sql = $"SELECT taskid FROM archive_record WHERE plan_name = @PlanName AND project_name = @ProjectName AND object_name = @ObjectName AND scene_name = @SceneName";   //4
                var records = await conn.QueryAsync<string>(sql, new { PlanName = planName, ProjectName = projectName, ObjectName = objectName, SceneName = sceneName });
                return [.. records];
            }
        }



        // 删除任务相关数据
        public async Task<(bool Success, string Message, Dictionary<string, int> Results)> DeleteTaskDataAsync(string taskid)
        {
            var results = new Dictionary<string, int>();
            var errors = new List<string>();

            using var conn = CreateConnection();
            await conn.OpenAsync();

            using var transaction = await conn.BeginTransactionAsync();

            try
            {
                // 1. 删除 agg 表
                try
                {
                    var aggRows = await conn.ExecuteAsync("DELETE FROM agg WHERE taskid = @taskid", new { Taskid = taskid }, transaction);
                    results["agg"] = aggRows;
                }
                catch (Exception ex)
                {
                    errors.Add($"agg 表删除失败: {ex.Message}");
                    results["agg"] = 0;
                }

                // 2. 删除 tps 表
                try
                {
                    var tpsRows = await conn.ExecuteAsync("DELETE FROM tps WHERE taskid = @taskid", new { Taskid = taskid }, transaction);
                    results["tps"] = tpsRows;
                }
                catch (Exception ex)
                {
                    errors.Add($"tps 表删除失败: {ex.Message}");
                    results["tps"] = 0;
                }

                // 3. 删除 monitor 表
                try
                {
                    var promRows = await conn.ExecuteAsync("DELETE FROM monitor WHERE taskid = @taskid", new { Taskid = taskid }, transaction);
                    results["prom"] = promRows;
                }
                catch (Exception ex)
                {
                    errors.Add($"monitor 表删除失败: {ex.Message}");
                    results["prom"] = 0;
                }

                // 4. 删除 speed 表
                try
                {
                    var speedRows = await conn.ExecuteAsync("DELETE FROM speed WHERE taskid = @taskid", new { Taskid = taskid }, transaction);
                    results["speed"] = speedRows;
                }
                catch (Exception ex)
                {
                    errors.Add($"speed 表删除失败: {ex.Message}");
                    results["speed"] = 0;
                }

                // 5. 删除 record 表
                try
                {
                    var recordRows = await conn.ExecuteAsync("DELETE FROM archive_record WHERE taskid = @taskid", new { Taskid = taskid }, transaction);
                    results["record"] = recordRows;
                }
                catch (Exception ex)
                {
                    errors.Add($"record 表删除失败: {ex.Message}");
                    results["record"] = 0;
                }

                // 如果有错误，回滚事务
                if (errors.Any())
                {
                    await transaction.RollbackAsync();
                    return (false, $"删除失败: {string.Join("; ", errors)}", results);
                }

                // 提交事务
                await transaction.CommitAsync();

                var totalRows = results.Values.Sum();
                return (true, $"成功删除 {totalRows} 条数据", results);
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                errors.Add($"事务执行失败: {ex.Message}");
                return (false, $"删除失败: {string.Join("; ", errors)}", results);
            }
        }
        #endregion
    }


    public class SaveBusiness
    {
        private readonly DbService _archiveService;
        private readonly TestServerAPI _testServerAPI;
        private readonly PrometheusAPI _prometheusAPI;
        public SaveBusiness(DbService archiveService, TestServerAPI testServerAPI, PrometheusAPI prometheusAPI)
        {
            _archiveService = archiveService;
            _testServerAPI = testServerAPI;
            _prometheusAPI = prometheusAPI;
        }

        public async Task<(bool result, object data)> ArchiveTaskidExistCheck(string taskid)
        {
            var (aggExists, aggCount) = await _archiveService.GetAggExistsAsync(taskid);
            var (tpsExists, tpsCount) = await _archiveService.GetTpsExistsAsync(taskid);
            var (promExists, promCount) = await _archiveService.GetPromExistsAsync(taskid);
            var (speedExists, speedCount) = await _archiveService.GetSpeedExistsAsync(taskid);
            if (aggExists || tpsExists || promExists || speedExists)
            {
                object data = new
                {
                    taskid,
                    agg = new { exists = aggExists, count = aggCount },
                    tps = new { exists = tpsExists, count = tpsCount },
                    monitor = new { exists = promExists, count = promCount },
                    speed = new { exists = speedExists, count = speedCount }
                };
                return (false, data);
            }
            return (true, "");
        }
        public async Task<(bool result, object data)> ArchiveTaskidTimeCheck(string taskid)
        {
            var testTimeDic = await _testServerAPI.GetTestTimeCompletedAsync(taskid);
            if (testTimeDic == null)
                return (false, taskid);
            return (true, "");
        }
        public async Task<(bool result, object data)> ArchiveTaskidAggCheck(string taskid)
        {
            var aggDataList = await _testServerAPI.GetArchiverAggDataAsync(taskid);
            if (aggDataList == null)
                return (false, taskid);
            return (true, "");
        }
        public async Task<(bool result, object data)> ArchiveTaskidTpsCheck(string taskid)
        {
            var tpsDataList = await _testServerAPI.GetArchiverTpsDataAsync(taskid);
            if (tpsDataList == null)
                return (false, taskid);
            return (true, "");
        }

    }

    public class AggShow
    {
        public string? Plan_name { get; set; }
        public string? Project_name { get; set; }
        public string? Object_name { get; set; }
        public string? Scene_name { get; set; }
        public string? Taskid { get; set; }
        public string? Version { get; set; }
        public string Label { get; set; } = string.Empty;
        public int Sample { get; set; }
        public int Avg { get; set; }
        public int Median { get; set; }
        public int Pct90 { get; set; }
        public int Pct95 { get; set; }
        public int Pct99 { get; set; }
        public int Min { get; set; }
        public int Max { get; set; }
        public string Error { get; set; } = string.Empty;
        public int Tps { get; set; }
        public int Rb { get; set; }
        public int Sb { get; set; }
    }


    public class Agg
    {
        public string? Taskid { get; set; }
        public string Label { get; set; } = string.Empty;
        public int Sample { get; set; }
        public int Avg { get; set; }
        public int Median { get; set; }
        public int Pct90 { get; set; }
        public int Pct95 { get; set; }
        public int Pct99 { get; set; }
        public int Min { get; set; }
        public int Max { get; set; }
        public string Error { get; set; } = string.Empty;
        public int Tps { get; set; }
        public int Rb { get; set; }
        public int Sb { get; set; }
    }

    public class Tps
    {
        public string Taskid { get; set; } = string.Empty;
        public string Times { get; set; } = string.Empty;
        public string Count { get; set; } = string.Empty;
        public string Throughput { get; set; } = string.Empty;
        public string Total_tps_split { get; set; } = string.Empty;
        public string Transaction_tps_split { get; set; } = string.Empty;
        public string Error { get; set; } = string.Empty;
        public string Error_info { get; set; } = string.Empty;
    }

    public class Prom
    {
        public string Taskid { get; set; } = string.Empty;
        public string System { get; set; } = string.Empty;
        public string Module { get; set; } = string.Empty;
        public string Ip { get; set; } = string.Empty;
        public string Data { get; set; } = string.Empty;
    }

    public class Speed
    {
        public string Taskid { get; set; } = string.Empty;
        public string Node { get; set; } = string.Empty;
        public string Data { get; set; } = string.Empty;
    }

    public class ArchiveRecord
    {
        public required string PlanName { get; set; } = string.Empty;
        public required string ProjectName { get; set; } = string.Empty;
        public required string ObjectName { get; set; } = string.Empty;
        public required string SceneName { get; set; } = string.Empty;
        public required string Version { get; set; } = string.Empty;
        public required string Taskid { get; set; } = string.Empty;
    }




    // 最底层：任务
    public class RecordTaskInfo
    {
        public string Taskid { get; set; } = string.Empty;
    }

    // 场景层
    public class RecordSceneInfo
    {
        public string SceneName { get; set; } = string.Empty;
        public List<RecordTaskInfo> Tasks { get; set; } = new();
    }

    // 对象层
    public class RecordObjectInfo
    {
        public string ObjectName { get; set; } = string.Empty;
        public List<RecordSceneInfo> Scenes { get; set; } = new();
    }

    // 项目层
    public class RecordProjectInfo
    {
        public string ProjectName { get; set; } = string.Empty;
        public List<RecordObjectInfo> Objects { get; set; } = new();
    }

    // 计划层（最顶层）
    public class RecordPlanInfo
    {
        public string PlanName { get; set; } = string.Empty;
        public List<RecordProjectInfo> Projects { get; set; } = new();
    }
}
