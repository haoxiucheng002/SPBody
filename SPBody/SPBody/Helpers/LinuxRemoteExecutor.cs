using Renci.SshNet;
using ConnectionInfo = Renci.SshNet.ConnectionInfo;

namespace SPBody.Helpers
{
    public class LinuxRemoteExecutor(string host, string username, string password, int port = 22) : IDisposable
    {
        private SshClient? _sshClient;
        private ScpClient? _scpClient;
        private readonly string _host = host;
        private readonly string _username = username;
        private readonly string _password = password;
        private readonly int _port = port;

        public bool Connect()
        {
            try
            {

                var connectionInfo = new ConnectionInfo(_host, _port, _username,
                new PasswordAuthenticationMethod(_username, _password))
                {
                    // 设置连接超时时间（秒）
                    Timeout = TimeSpan.FromSeconds(10)
                };

                _sshClient = new SshClient(connectionInfo);
                _sshClient.KeepAliveInterval = TimeSpan.FromSeconds(60); // 每60秒发送保活消息
                _sshClient.Connect();

                // 创建并连接 SCP 客户端（复用连接信息）
                _scpClient = new ScpClient(connectionInfo);
                _scpClient.OperationTimeout = TimeSpan.FromSeconds(300); // 基础5分钟
                _scpClient.Connect();

                return _sshClient.IsConnected && _scpClient.IsConnected;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"连接失败: {ex.Message}");
                throw;
            }
        }

        public void UploadFile(string localPath, string remotePath)
        {
            try
            {
                if (_scpClient == null || !_scpClient.IsConnected)
                {
                    throw new InvalidOperationException("SCP未连接，请先调用Connect()");
                }

                // 确保远程路径使用正斜杠
                remotePath = remotePath.Replace("\\", "/");

                using var fileStream = new FileStream(localPath, FileMode.Open);
                _scpClient.Upload(fileStream, remotePath);
                //Console.WriteLine($"文件上传成功: {localPath} -> {remotePath}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"文件上传失败: {ex.Message}");
                throw;
            }
        }

        public async Task UploadFileAsync(string localPath, string remotePath)
        {
            await Task.Run(() => UploadFile(localPath, remotePath));
        }
        public async Task UploadFileAsync123(string localPath, string remotePath, CancellationToken cancellationToken)
        {
            await Task.Run(() => UploadFile(localPath, remotePath), cancellationToken);
        }
        public async Task UploadFileAsync(string localPath, string remotePath, CancellationToken cancellationToken)
        {
            // 检查取消
            cancellationToken.ThrowIfCancellationRequested();

            using (var fileStream = new FileStream(localPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true))
            using (var sftp = new Renci.SshNet.SftpClient(_host, _username, _password))
            {
               // _logger.Information($"[{_host}] 连接SFTP...");
                await Task.Run(() => sftp.Connect(), cancellationToken);

                try
                {
                    cancellationToken.ThrowIfCancellationRequested();
                 //   _logger.Information($"[{_host}] 开始上传 {Path.GetFileName(localPath)}...");

                    using (var remoteStream = sftp.OpenWrite(remotePath))
                    {
                        var buffer = new byte[81920]; // 80KB 缓冲区
                        int bytesRead;
                        long totalBytesRead = 0;
                        var fileInfo = new FileInfo(localPath);

                        while ((bytesRead = await fileStream.ReadAsync(buffer, 0, buffer.Length, cancellationToken)) > 0)
                        {
                            // 每次读取后检查取消
                            cancellationToken.ThrowIfCancellationRequested();

                            // 写入远程文件
                            await remoteStream.WriteAsync(buffer, 0, bytesRead, cancellationToken);

                            totalBytesRead += bytesRead;
                            var progress = (int)((totalBytesRead * 100) / fileInfo.Length);

                            // 每10%进度记录一次日志
                            //if (progress % 10 == 0)
                            //{
                            //    _logger.Debug($"[{_host}] 上传进度: {progress}%");
                            //}

                            // 每次写入后检查取消
                            cancellationToken.ThrowIfCancellationRequested();
                        }
                    }

                    //_logger.Information($"[{_host}] 上传完成 {Path.GetFileName(localPath)}");
                }
                finally
                {
                    if (sftp.IsConnected)
                    {
                        sftp.Disconnect();
                    }
                }
            }
        }

        public void DownloadFile(string remotePath, string localPath)
        {
            try
            {
                if (_scpClient == null || !_scpClient.IsConnected)
                {
                    throw new InvalidOperationException("SCP未连接，请先调用Connect()");
                }

                // 创建本地目录（如果不存在）
                string? localDir = Path.GetDirectoryName(localPath);
                if (!string.IsNullOrEmpty(localDir) && !Directory.Exists(localDir))
                {
                    Directory.CreateDirectory(localDir);
                }

                using (var fileStream = new FileStream(localPath, FileMode.Create))
                {
                    _scpClient.Download(remotePath, fileStream);
                }
                Console.WriteLine($"文件下载成功: {remotePath} -> {localPath}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"文件下载失败: {ex.Message}");
                throw;
            }
        }

        public void UploadDirectory(string localDirectory, string remoteDirectory)
        {
            try
            {
                if (_scpClient == null || !_scpClient.IsConnected)
                {
                    throw new InvalidOperationException("SCP未连接，请先调用Connect()");
                }

                var localDir = new DirectoryInfo(localDirectory);
                if (!localDir.Exists)
                {
                    throw new DirectoryNotFoundException($"本地目录不存在: {localDirectory}");
                }

                // 确保远程路径使用正斜杠
                remoteDirectory = remoteDirectory.Replace("\\", "/");

                // 先在远程创建根目录
                CreateRemoteDirectory(remoteDirectory);

                // 递归上传所有文件
                UploadDirectoryRecursive(localDir, remoteDirectory);
                Console.WriteLine($"目录上传完成: {localDirectory} -> {remoteDirectory}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"目录上传失败: {ex.Message}");
                throw;
            }
        }

        private void UploadDirectoryRecursive(DirectoryInfo localDir, string remotePath)
        {
            try
            {
                if(_scpClient == null)
                    throw new InvalidOperationException("SCP未连接，请先调用Connect()");

                // 确保当前远程目录存在
                CreateRemoteDirectory(remotePath);

                // 上传当前目录下的所有文件
                foreach (var file in localDir.GetFiles())
                {
                    string remoteFile = $"{remotePath}/{file.Name}";
                    using (var fileStream = file.OpenRead())
                    {
                        _scpClient.Upload(fileStream, remoteFile);
                    }
                    Console.WriteLine($"上传文件: {file.FullName} -> {remoteFile}");
                }

                // 递归处理子目录
                foreach (var subDir in localDir.GetDirectories())
                {
                    string remoteSubDir = $"{remotePath}/{subDir.Name}";
                    UploadDirectoryRecursive(subDir, remoteSubDir);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"上传目录 {localDir.FullName} 时出错: {ex.Message}");
                throw;
            }
        }

        private void CreateRemoteDirectory(string remotePath)
        {
            try
            {
                // 使用 SSH 执行 mkdir 命令创建目录
                if (_sshClient != null && _sshClient.IsConnected)
                {
                    var cmd = _sshClient.CreateCommand($"mkdir -p \"{remotePath}\"");
                    cmd.Execute();

                    if (cmd.ExitStatus != 0)
                    {
                        throw new Exception($"创建远程目录失败: {cmd.Error}");
                    }
                }
                else
                {
                    throw new InvalidOperationException("SSH未连接，无法创建远程目录");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"创建远程目录 {remotePath} 失败: {ex.Message}");
                throw;
            }
        }

        public CommandResult ExecuteCommand(string command)
        {
            var result = new CommandResult();

            try
            {
                if (_sshClient == null || !_sshClient.IsConnected)
                {
                    throw new InvalidOperationException("SSH未连接，请先调用Connect()");
                }
             

                var cmd = _sshClient.CreateCommand(command);
                var exitCode = cmd.ExitStatus == null ? -1 : (int)cmd.ExitStatus;
                result.Output = cmd.Execute();
                result.ExitCode = exitCode;
                result.Error = cmd.Error;
                result.Success = cmd.ExitStatus == 0;
            }
            catch (Exception ex)
            {
                result.Success = false;
                result.Error = ex.Message;
            }

            return result;
        }

        public async Task<CommandResult> ExecuteCommandAsync(string command)
        {
            return await Task.Run(() => ExecuteCommand(command));
        }
        public async Task<CommandResult> ExecuteCommandAsync123(string command, CancellationToken cancellationToken)
        {
            return await Task.Run(() => ExecuteCommand(command), cancellationToken);
        }
        public async Task<CommandResult> ExecuteCommandAsync(string command, CancellationToken cancellationToken)
        {
            var result = new CommandResult();

            //_logger.Information($"[{_host}] 执行命令: {command}");

            using (var client = new Renci.SshNet.SshClient(_host, _username, _password))
            {
                // 连接前检查取消
                cancellationToken.ThrowIfCancellationRequested();

                await Task.Run(() => client.Connect(), cancellationToken);

                try
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    using (var cmd = client.CreateCommand(command))
                    {
                        // 开始执行命令
                        var asyncResult = cmd.BeginExecute();

                        // 创建取消注册，当取消时终止命令
                        using (cancellationToken.Register(() =>
                        {
                            //_logger.Warning($"[{_host}] 命令执行被取消: {command}");
                            cmd.CancelAsync();
                        }))
                        {
                            // 等待命令完成或取消
                            try
                            {
                                cmd.EndExecute(asyncResult);

                                result.Success = true;
                                result.Output = cmd.Result;
                                result.Error = cmd.Error;

                                //_logger.Information($"[{_host}] 命令执行成功");
                            }
                            catch (Exception ex)
                            {
                                // 检查是否因为取消导致的异常
                                if (cancellationToken.IsCancellationRequested)
                                {
                                    //_logger.Warning($"[{_host}] 命令执行因取消而中断");
                                    throw new OperationCanceledException(cancellationToken);
                                }

                                result.Success = false;
                                result.Error = ex.Message;
                                //_logger.Fail($"[{_host}] 命令执行失败: {ex.Message}");
                                throw;
                            }
                        }
                    }
                }
                finally
                {
                    if (client.IsConnected)
                    {
                        client.Disconnect();
                    }
                }
            }

            return result;
        }


        public void Disconnect()
        {
            _sshClient?.Disconnect();
            _scpClient?.Disconnect();
        }

        public void Dispose()
        {
            Disconnect();
            _sshClient?.Dispose();
            _scpClient?.Dispose();
        }
    }

    public class CommandResult
    {
        public bool Success { get; set; }
        public string Output { get; set; } = string.Empty;
        public string Error { get; set; } = string.Empty;
        public int ExitCode { get; set; }
    }
}