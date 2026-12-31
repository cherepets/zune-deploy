namespace ZuneDeploy.XNA.Channels;

public interface IFileDeployChannel {
    public Task PutFileInContainerAsync(string filePath, Stream fileContent);
    public event EventHandler<ushort>? OnBytesWritten;
}
