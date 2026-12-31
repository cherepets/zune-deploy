using ZuneDeploy.XNA.Channels;
using ZuneDeploy.XNA.Data;

internal static class FileDeployUtil {
    public static async Task DeployFileAsync(IFileDeployChannel channel, ContainerFile file) {
        await DeployFileInternalAsync(channel, file, false);
    }

    public static async Task DeployThumbnailAsync(GameDeployChannel channel, ContainerFile file) {
        await DeployFileInternalAsync(channel, file, true);
    }

    private static async Task DeployFileInternalAsync(IFileDeployChannel channel, ContainerFile file, bool isThumbnail) {
        Spinner.Start($"Deploying {file.PathInContainer}");
        long maxBytes = 0;
        long totalBytes = 0;
        string currentFilePath = "n/a";
        void SpinnerUpdate(object? _, ushort bytes) {
            totalBytes += bytes;
            int progress = (int)(totalBytes / (double)maxBytes * 100);
            Spinner.SetLabel($"Deploying {currentFilePath} ({progress}%)");
        }

        channel.OnBytesWritten += SpinnerUpdate;
        try {
            using var fs = file.Open();
            currentFilePath = file.PathInContainer;
            maxBytes = fs.Length;
            totalBytes = 0;
            await UploadFileToDeviceAsync(channel, file, fs, isThumbnail);
        } catch (Exception e) {
            Spinner.Stop($"File Deploy Failed: {e.Message}", true);
            throw;
        } finally {
            channel.OnBytesWritten -= SpinnerUpdate;
        }

        Spinner.Stop($"Deployed {file.PathInContainer}");
    }

    private static async Task UploadFileToDeviceAsync(IFileDeployChannel channel, ContainerFile file, Stream fs, bool isThumbnail) {
        if (isThumbnail) {
            if (channel is GameDeployChannel gameDeployChannel) {
                await gameDeployChannel.PutThumbnailInContainerAsync(fs);
            } else {
                throw new Exception("Cannot set thumbnail for runtime container");
            }
        } else {
            await channel.PutFileInContainerAsync(file.PathInContainer, fs);
        }
    }
}
