using Microsoft.AspNetCore.Http.Json;
using Microsoft.OpenApi;
using Serilog;
using SPBody.Helpers;
using SPBody.Services;
using System.Text.Json;

try
{
    var builder = WebApplication.CreateBuilder(args);
    string logsPath = Tools.GetLogsFilePath(builder.Configuration);
    // 配置主机使用 Serilog
    builder.Host.UseSerilog((context, services, configuration) =>
    {
        // 从 appsettings.json 读取配置
        configuration
            .ReadFrom.Configuration(context.Configuration)
            .ReadFrom.Services(services)  // 允许从依赖注入服务读取
            .Enrich.FromLogContext();
        configuration.WriteTo.File(
            //encoding: System.Text.Encoding.UTF8,  // 指定 UTF-8 编码
            path: logsPath
        );
    });




    builder.WebHost.ConfigureKestrel(serverOptions =>
    {
        // 监听所有IP的5000端口（HTTP）
        serverOptions.ListenAnyIP(5000);
    });

    // 1. CORS配置（允许所有，不带Credentials）
    builder.Services.AddCors(options =>
    {
        options.AddDefaultPolicy(policy =>
        {
            policy.AllowAnyOrigin()
                  .AllowAnyMethod()
                  .AllowAnyHeader();
        });

        // 也可以使用命名策略
        options.AddPolicy("AllowAll", policy =>
        {
            policy.AllowAnyOrigin()
                  .AllowAnyMethod()
                  .AllowAnyHeader();
        });
    });

    //string mysqlConnectionString = await DbService.ConnectionString();
    //builder.Services.AddSingleton<DbService>(provider => new DbService(mysqlConnectionString));
    var (influxUrl,influxDb) = ConfigInfo.GetInfluxDbConfig();
    builder.Services.AddSingleton<InfluxService>(provider => new InfluxService(influxUrl, influxDb));

    // 2. 添加控制器
    builder.Services.AddControllers();

    // 3. 添加API探索器
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen();

    builder.Services.AddHttpClient();

    //AddSingleton AddScoped
    builder.Services.AddSingleton<HttpRequestService>();
    builder.Services.AddSingleton<PrometheusAPI>();
    builder.Services.AddSingleton<LineImagesService>();
    builder.Services.AddSingleton<ReportService>();
    builder.Services.AddSingleton<TestServerAPI>();
    builder.Services.AddSingleton<IFileDownloadService, FileDownloadService>();
    //builder.Services.AddSingleton<SaveBusiness>();

    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen();

    var app = builder.Build();




    // 启动时预热数据库连接
    //using (var scope = app.Services.CreateScope())
    //{
    //    var database = scope.ServiceProvider.GetRequiredService<DbService>();
    //    await database.WarmUpAsync();
    //}

    // 4. 在管道中启用CORS（必须在UseRouting之后，UseEndpoints之前）
    app.UseRouting();  // 先启用路由

    app.UseCors();  // 使用默认策略
                    // 或 app.UseCors("AllowAll");  // 使用命名策略

    // 5. 开发环境配置
    //if (app.Environment.IsDevelopment())
    //{
    app.UseSwagger();
    app.UseSwaggerUI();

    //}
    // 注释掉 HTTPS 重定向
    //app.UseHttpsRedirection();
    app.UseAuthorization();

    // 6. 配置终结点
    app.MapControllers();
    
    app.Run();
}
catch (Exception ex)
{
    // 启动时的错误日志
    Log.Fatal(ex, "应用程序启动失败");
}
finally
{
    Log.CloseAndFlush();
}

