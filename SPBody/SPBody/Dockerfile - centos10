# LYR 基础镜像
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS base

# 安装字体库支持
RUN apt-get update && \
    apt-get install -y --no-install-recommends \
    libfreetype6 \
    libfontconfig1 \
    fontconfig \
    openssl \
    ca-certificates && \
    rm -rf /var/lib/apt/lists/*

# 环境变量
ENV DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false \
    COMPlus_EnableDiagnostics=0 \
    LD_LIBRARY_PATH=/usr/lib64:/lib64 \
    COMPlus_ThreadPool_ForceMinWorkerThreads=8 \
    COMPlus_ThreadPool_ForceMaxThreads=50 \
    DOTNET_SYSTEM_IO_USEASYNCIO=true \
    DOTNET_SYSTEM_IO_PIPES_USEASYNCIO=true \
    DOTNET_GCHeapCount=4 \
    DOTNET_GCServer=true \
    DOTNET_GCConcurrent=true \
    DOTNET_GCCpuGroup=false

WORKDIR /app
EXPOSE 8080

# 构建阶段
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src

COPY ["SPBody.csproj", "./"]
RUN dotnet restore "./SPBody.csproj"

COPY . .
WORKDIR "/src"
RUN dotnet build "./SPBody.csproj" -c $BUILD_CONFIGURATION -o /app/build

# 发布阶段
FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./SPBody.csproj" -c $BUILD_CONFIGURATION -o /app/publish \
    /p:RuntimeIdentifier=linux-x64 \
    /p:SelfContained=true && \
    chown -R 1000:1000 /app/publish && \
    chmod -R 775 /app/publish

# 最终镜像
FROM base AS final

# 在服务器执行id命令查看当前id
ARG USER_ID=2003
ARG GROUP_ID=2004
ARG USER_NAME=ebus

RUN groupadd -g ${GROUP_ID} ${USER_NAME} && \
    useradd -u ${USER_ID} -g ${USER_NAME} -m -s /bin/bash ${USER_NAME}

WORKDIR /app
#COPY --from=publish /app/publish .
COPY --from=publish --chown=${USER_NAME}:${USER_NAME} /app/publish/. .

# 递归修改所有文件权限
#RUN chown -R ${USER_NAME}:${USER_NAME} /app

USER ${USER_NAME}

ENTRYPOINT ["dotnet", "SPBody.dll"]